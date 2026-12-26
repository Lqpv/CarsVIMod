//! The installed cars, for the mod's menu: its cars page lists them, and the one picked is put in front of
//! the player, the player in its seat. No code to type.
//!
//! The cars are those of `mods\CarsVIMod\cars`: the new ones (`new\<car>`, by the title of their `car.txt`)
//! and the game cars that got another model (`<car>_hi.zft`, by the game's name).
//!
//! The car is made by the game's own routine for its vehicle cheats, which takes any model name: it loads the
//! model, puts the car before the player and remembers it, to take it away at the next one. Here the
//! remembered car is forgotten first, so every car stays. The routine must run on the game's own turn: it
//! is called from a hook on a routine the game's scripts call every frame (the one answering "who is the
//! player"), never from another thread.
//!
//! A model that is not in memory yet the routine loads at once, which the game does not allow in the
//! middle of its scripts (it stops itself). So the model is asked for first, the quiet way, and the routine
//! is called only when the game says the model is there.

use std::path::Path;
use std::sync::atomic::{AtomicBool, AtomicU64, AtomicUsize, Ordering::Relaxed};
use std::sync::{Mutex, OnceLock};

use crate::cars::hook::{self, Regs};
use crate::cars::log;

/// The handler of the scripts' "who is the player" (push rsi; push rdi; push rbx; sub rsp, 0x30): called by
/// the game's scripts every frame, on the game's own turn.
const TURN: usize = 0x450_4480;
const TURN_HEAD: [u8; 7] = [0x56, 0x57, 0x53, 0x48, 0x83, 0xEC, 0x30];
/// The game's maker of a cheat's vehicle: `rcx` the model's name (64 bits).
const MAKE: usize = 0x301_1D30;
const MAKE_HEAD: [u8; 8] = [0x56, 0x48, 0x81, 0xEC, 0xE0, 0x07, 0x00, 0x00];
/// The game's lookup of a model by name: `rcx` the name, `rdx` where its number goes, `r8b` 0.
const MODEL: usize = 0xB_F810;
const MODEL_HEAD: [u8; 7] = [0x56, 0x57, 0x55, 0x53, 0x48, 0x85, 0xC9];
/// No model: all 22 bits of a model's number set.
const NO_MODEL: u32 = 0x3F_FFFF;
/// A request for a model, kept in 16 bits: made (`rcx` the request, `rdx` the model's number, `r8` the
/// asker's tag below, `r9` a zero, then 9, 1, 0 and sixteen zero bytes), asked whether it is loaded, let go.
const ASK: usize = 0x7A_0F90;
const ASK_HEAD: [u8; 8] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55, 0x41, 0x54];
const ASK_TAG: usize = 0xAAE_B6EC;
const LOADED: usize = 0x51E_7FF0;
const LOADED_HEAD: [u8; 8] = [0x56, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x89, 0xCE];
const DROP: usize = 0x52D_56F0;
const DROP_HEAD: [u8; 8] = [0x56, 0x48, 0x83, 0xEC, 0x20, 0x0F, 0xB7, 0x01];
/// How long a model may take to load.
const PATIENCE: std::time::Duration = std::time::Duration::from_secs(40);
/// How long the game's scripts may take to come round to a car asked for.
const TURN_PATIENCE: std::time::Duration = std::time::Duration::from_secs(8);
/// The handle of the last car made so (the next one takes it away); its low 17 bits all set = none.
const LAST: usize = 0x6A9_3230;
const NONE: u32 = 0x1_FFFF;
/// The player's object, read by the maker without a check: null before the world is there.
const PLAYER: usize = 0xAB5_6E38;

/// A car's object by its handle (`ecx`), or null; and the script's own name (16 bytes at `rdx`) for an
/// object (`rcx`; `r8d` 2), which is what the scripts' routines take.
const OBJECT: usize = 0x4DD_0BD0;
const OBJECT_HEAD: [u8; 8] = [0x89, 0xC8, 0x25, 0xFF, 0xFF, 0x01, 0x00, 0x3D];
const SCRIPT_NAME: usize = 0x2A_6520;
const SCRIPT_NAME_HEAD: [u8; 8] = [0x41, 0x56, 0x56, 0x57, 0x53, 0x48, 0x83, 0xEC];
/// The scripts' "put this ped in this vehicle" (ped, vehicle, seat: -1 the driver's).
const INTO: usize = 0x4BF_8EA0;
const INTO_HEAD: [u8; 8] = [0x56, 0x48, 0x83, 0xEC, 0x40, 0x83, 0x79, 0x10];
/// How long the game may take to make the car before the player is left outside it.
const SEAT_PATIENCE: std::time::Duration = std::time::Duration::from_secs(6);

struct Car {
    title: String,
    /// Its name in the game, and that name's hash.
    car: String,
    name: u64,
    /// One of `new\`: a car of its own.
    new: bool,
}

static CARS: OnceLock<Vec<Car>> = OnceLock::new();
static BASE: AtomicUsize = AtomicUsize::new(0);
/// The model asked for, until the game's turn takes it.
static WANT: AtomicU64 = AtomicU64::new(0);
/// Where the last car asked for stands, for the menu.
static SAID: Mutex<Said> = Mutex::new(Said { word: "", about: String::new(), title: String::new(), since: None });

/// `word`: "" nothing asked; "loading"; "made"; else why it did not come, as Menu.cs words it (`carsaid`):
/// "world", "slow", "noturn", "notmade", "nohook", or one of addon.rs's.
#[derive(Clone)]
pub struct Said {
    pub word: &'static str,
    /// The car or file the reason is about.
    pub about: String,
    pub title: String,
    since: Option<std::time::Instant>,
}

fn say(word: &'static str, about: &str) {
    let mut said = SAID.lock().unwrap_or_else(|e| e.into_inner());
    said.word = word;
    said.about = about.to_string();
}

/// Where the last car asked for stands now.
pub fn said() -> Said {
    let mut said = SAID.lock().unwrap_or_else(|e| e.into_inner());
    // Still not taken: the game's scripts are not running (a loading screen, or a menu of the game's).
    if said.word == "loading" && WANT.load(Relaxed) != 0 && said.since.is_some_and(|t| t.elapsed() > TURN_PATIENCE) {
        WANT.store(0, Relaxed);
        said.word = "noturn";
        log("car list: the game's scripts did not take the car asked for");
    }
    said.clone()
}

/// The menu was opened: what was said of an earlier car is old.
pub fn hush() {
    let mut said = SAID.lock().unwrap_or_else(|e| e.into_inner());
    if said.word != "loading" {
        said.word = "";
    }
}
/// The model being loaded (its name), 0 = none; the rest of that state is the game's turn's own.
static LOADING: AtomicU64 = AtomicU64::new(0);

/// Only the game's turn touches it.
struct Turn {
    request: u16,
    since: Option<std::time::Instant>,
    looked: Option<std::time::Instant>,
    /// A car was asked of the game: the player goes in it when it is there.
    seat: Option<std::time::Instant>,
}
static mut TURN_STATE: Turn = Turn { request: 0, since: None, looked: None, seat: None };
/// A car is waited for, to seat the player in.
static SEATING: AtomicBool = AtomicBool::new(false);
/// This turn is our own call of the hooked routine.
static INSIDE: AtomicBool = AtomicBool::new(false);
/// Off when the game's seat routines are not where they are known: the car is left before the player.
static SEAT: AtomicBool = AtomicBool::new(true);

/// The game's context of a script routine's call.
#[repr(C)]
struct Native {
    args: *mut u64,
    ret: *mut u64,
    argc: i32,
    _rest: [u8; 0x2c],
}

/// A script routine of the game called as the running script.
///
/// # Safety
/// `at` is the routine's address in the game's image, and this is a script's turn.
unsafe fn native(at: usize, args: &mut [u64]) -> [u64; 4] {
    let mut ret = [0u64; 4];
    let mut ctx = Native { args: args.as_mut_ptr(), ret: ret.as_mut_ptr(), argc: args.len() as i32, _rest: [0; 0x2c] };
    // SAFETY: the caller's promise; the context is laid out as the game's.
    unsafe {
        let f: unsafe extern "C" fn(*mut Native) = std::mem::transmute(at);
        f(&mut ctx);
    }
    ret
}

/// The player into the driver's seat of the car the game just made, once it is there. True when done with
/// it (seated, or given up).
///
/// # Safety
/// On the game's turn, the routines at their known places.
unsafe fn seat(base: usize, since: std::time::Instant) -> bool {
    // SAFETY: the caller's promise.
    unsafe {
        let last = ((base + LAST) as *const u32).read_unaligned();
        let object: unsafe extern "C" fn(u32) -> usize = std::mem::transmute(base + OBJECT);
        let car = if last & NONE == NONE { 0 } else { object(last) };
        if car == 0 {
            if since.elapsed() > SEAT_PATIENCE {
                log("car list: the car did not show up in time: the player stays outside");
                say("notmade", "");
                return true;
            }
            return false;
        }
        say("made", "");
        let mut name = [0u64; 2];
        let script_name: unsafe extern "C" fn(usize, *mut [u64; 2], u32) = std::mem::transmute(base + SCRIPT_NAME);
        script_name(car, &mut name, 2);
        if name[0] == 0 {
            log("car list: the car has no name for the scripts: the player stays outside");
            return true;
        }
        INSIDE.store(true, Relaxed);
        let ped = native(base + TURN, &mut [0; 2]);
        INSIDE.store(false, Relaxed);
        if ped[0] == 0 {
            return true;
        }
        crate::crashlog::doing(2);
        native(base + INTO, &mut [ped[0], ped[1], name[0], name[1], 0xFFFF_FFFF, 0]);
        crate::crashlog::doing(0);
        log("car list: the player was put in the driver's seat");
        true
    }
}

/// The installed cars of `dir` (`mods\carloader`), the new ones first, each group by name.
fn cars(dir: &Path) -> Vec<Car> {
    let mut new = Vec::new();
    for entry in std::fs::read_dir(dir.join("new")).into_iter().flatten().flatten() {
        let path = entry.path();
        let Some(car) = path.file_name().and_then(|n| n.to_str()).map(str::to_ascii_lowercase) else { continue };
        if !path.join(format!("{car}_hi.zft")).is_file() {
            continue;
        }
        let info = std::fs::read_to_string(path.join("car.txt")).unwrap_or_default();
        let title = info.lines().find_map(|l| l.trim().strip_prefix("title=")).map(str::trim).filter(|t| !t.is_empty()).unwrap_or(&car).to_string();
        new.push((title, car));
    }
    let mut swapped = Vec::new();
    for entry in std::fs::read_dir(dir).into_iter().flatten().flatten() {
        let path = entry.path();
        let Some(file) = path.file_name().and_then(|n| n.to_str()).map(str::to_ascii_lowercase) else { continue };
        if let Some(car) = file.strip_suffix("_hi.zft").filter(|c| !c.is_empty() && path.is_file()) {
            swapped.push((car.to_string(), car.to_string()));
        }
    }
    new.sort();
    swapped.sort();
    let car = |new: bool| move |(title, car): (String, String)| Car { title, name: crate::cars::name64(&car), car, new };
    new.into_iter().map(car(true)).chain(swapped.into_iter().map(car(false))).collect()
}

/// The installed cars' titles, in the list's order (for the mod's menu).
pub fn titles() -> Vec<String> {
    CARS.get().map(|c| c.iter().map(|car| car.title.clone()).collect()).unwrap_or_default()
}

/// True once the game's turn is hooked: a car asked for will come.
pub fn ready() -> bool {
    BASE.load(Relaxed) != 0
}

/// Asks for the car of that place in the list; it is made before the player on one of the game's next turns.
pub fn spawn(index: usize) {
    let Some(car) = CARS.get().and_then(|c| c.get(index)) else { return };
    // The same car pressed again while it loads: it goes on loading.
    let same = LOADING.load(Relaxed) == car.name || WANT.load(Relaxed) == car.name;
    if same && said().word == "loading" {
        return;
    }
    log(&format!("car list: {} ({}) asked for from the menu", car.title, car.car));
    let why = if !ready() {
        Some(("nohook", String::new()))
    } else if car.new {
        crate::cars::addon::problem(car.name).map(|w| (w.word, w.about))
    } else {
        None
    };
    let mut said = SAID.lock().unwrap_or_else(|e| e.into_inner());
    said.title = car.title.clone();
    said.since = Some(std::time::Instant::now());
    if let Some((word, about)) = why {
        log(&format!("car list: it cannot come: {word} {about}"));
        said.word = word;
        said.about = about;
        return;
    }
    said.word = "loading";
    said.about.clear();
    WANT.store(car.name, Relaxed);
}

/// Reads the cars and the settings; false when there is nothing to list.
pub fn load(dir: &Path) -> bool {
    let found = cars(dir);
    if found.is_empty() {
        return false;
    }
    log(&format!("car list: {} cars", found.len()));
    CARS.set(found).is_ok()
}

/// Hooks the game's turn and starts the list. `base`/`size`: the game image, already known to be this build.
///
/// # Safety
/// The game's mapped image, before any of its code runs.
pub unsafe fn install(base: usize, size: usize) {
    if CARS.get().is_none() {
        return;
    }
    // SAFETY: inside the mapped image.
    let known = unsafe {
        crate::cars::bytes_are(base, size, MAKE, &MAKE_HEAD)
            && crate::cars::bytes_are(base, size, TURN, &TURN_HEAD)
            && crate::cars::bytes_are(base, size, MODEL, &MODEL_HEAD)
            && crate::cars::bytes_are(base, size, ASK, &ASK_HEAD)
            && crate::cars::bytes_are(base, size, LOADED, &LOADED_HEAD)
            && crate::cars::bytes_are(base, size, DROP, &DROP_HEAD)
    };
    // SAFETY: inside the mapped image.
    if !unsafe { crate::cars::bytes_are(base, size, OBJECT, &OBJECT_HEAD) && crate::cars::bytes_are(base, size, SCRIPT_NAME, &SCRIPT_NAME_HEAD) && crate::cars::bytes_are(base, size, INTO, &INTO_HEAD) } {
        SEAT.store(false, Relaxed);
        log("car list: the game's seat routines are not where they are known: cars come empty");
    }
    if !known || LAST + 4 > size || PLAYER + 8 > size || ASK_TAG + 8 > size {
        log("car list: the game's code is not where it is known: no list");
        return;
    }
    // SAFETY: the game's mapped code, its first bytes checked; no game code has run yet.
    if let Err(e) = unsafe { hook::hook_entry(base + TURN, &TURN_HEAD, on_turn) } {
        log(&format!("car list: the hook failed ({e}): no list"));
        return;
    }
    BASE.store(base, Relaxed);
    // (the list itself is a page of the mod's menu: menu.rs of the crate)
}

/// On the game's turn: the model asked for is requested, and once it is loaded the car is made.
unsafe extern "C" fn on_turn(_regs: *mut Regs) {
    if INSIDE.load(Relaxed) || (WANT.load(Relaxed) == 0 && LOADING.load(Relaxed) == 0 && !SEATING.load(Relaxed)) {
        return;
    }
    let base = BASE.load(Relaxed);
    if base == 0 {
        return;
    }
    // SAFETY: the game's own data and routines at their known places (checked at the start), on its turn;
    // the state is this turn's alone (the scripts run one at a time).
    unsafe {
        let state = &mut *std::ptr::addr_of_mut!(TURN_STATE);
        let drop_request = |state: &mut Turn| {
            let drop: unsafe extern "C" fn(*mut u16) = std::mem::transmute(base + DROP);
            drop(&mut state.request);
            state.request = 0;
            state.since = None;
            LOADING.store(0, Relaxed);
        };
        let asked = WANT.swap(0, Relaxed);
        if asked != 0 {
            if LOADING.load(Relaxed) != 0 {
                drop_request(state);
            }
            if std::ptr::read_unaligned((base + PLAYER) as *const u64) == 0 {
                say("world", "");
                log("car list: the player is not in the world yet");
                return;
            }
            let mut model = NO_MODEL;
            let lookup: unsafe extern "C" fn(u64, *mut u32, u8) -> u64 = std::mem::transmute(base + MODEL);
            lookup(asked, &mut model, 0);
            if !model & NO_MODEL == 0 {
                let car = CARS.get().and_then(|c| c.iter().find(|c| c.name == asked));
                // (a game car the game does not know: nothing of the new cars' tables)
                let (word, about) = match car.filter(|c| c.new) {
                    Some(c) => {
                        let why = crate::cars::addon::unknown(&c.car);
                        (why.word, why.about)
                    }
                    None => ("notmade", String::new()),
                };
                say(word, &about);
                log(&format!("car list: the game knows no model {asked:#018x} ({about}): {word}"));
                return;
            }
            let ask: unsafe extern "C" fn(*mut u16, *const u32, usize, *const u32, u8, u8, u8, *const [u64; 2]) = std::mem::transmute(base + ASK);
            let (numbers, zeros) = ([model, 0u32], [0u64; 2]);
            ask(&mut state.request, numbers.as_ptr(), base + ASK_TAG, numbers.as_ptr().add(1), 9, 1, 0, &zeros);
            state.since = Some(std::time::Instant::now());
            state.looked = None;
            LOADING.store(asked, Relaxed);
            log(&format!("car list: asked the game to load {asked:#018x} (model {model:#x})"));
        }
        if let Some(asked) = state.seat {
            if state.looked.is_some_and(|t| t.elapsed().as_millis() < 50) {
                return;
            }
            state.looked = Some(std::time::Instant::now());
            // a quarter of a second for the car to stand before the player goes in
            if asked.elapsed().as_millis() > 250 && seat(base, asked) {
                state.seat = None;
                SEATING.store(false, Relaxed);
            }
            return;
        }
        let name = LOADING.load(Relaxed);
        let Some(since) = state.since.filter(|_| name != 0) else { return };
        // the scripts ask who the player is many times a frame: one look every 50 ms is plenty
        if state.looked.is_some_and(|t| t.elapsed().as_millis() < 50) {
            return;
        }
        state.looked = Some(std::time::Instant::now());
        let loaded: unsafe extern "C" fn(*mut u16) -> u8 = std::mem::transmute(base + LOADED);
        if loaded(&mut state.request) & 1 == 0 {
            if since.elapsed() > PATIENCE {
                drop_request(state);
                say("slow", "");
                log(&format!("car list: {name:#018x} did not load in time"));
            }
            return;
        }
        let last = (base + LAST) as *mut u32;
        last.write_unaligned(last.read_unaligned() | NONE);
        let make: unsafe extern "C" fn(u64) = std::mem::transmute(base + MAKE);
        crate::crashlog::game(base);
        crate::crashlog::doing(1);
        make(name);
        crate::crashlog::doing(0);
        log(&format!("car list: {name:#018x} loaded after {} ms, the game was asked to make it", since.elapsed().as_millis()));
        drop_request(state);
        if SEAT.load(Relaxed) {
            state.seat = Some(std::time::Instant::now());
            SEATING.store(true, Relaxed);
        } else {
            say("made", "");
        }
    }
}

