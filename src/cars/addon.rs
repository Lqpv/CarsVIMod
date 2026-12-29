//! New cars: cars with names of their own, beside the game's (nothing of the game's is replaced).
//!
//! Czft writes them under `mods\carloader\new`:
//!
//! ```text
//! new\<car>\<car>.zft, <car>_hi.zft, <car>_mid.zft     the car's three model files
//! new\<car>\hullinfo.zmt, handlinginfo.zmt, vehicleinfostr.zmt
//!                                                      its three side records (the game names them `<car>/<record>`)
//! new\<car>\car.txt                                    `group=<the vehicle archive whose asset map lists it>`
//! new\<group>.zmt                                      that archive's asset map with the new cars' rows added
//! new\vehiclehandling.zmt                              the game's handling table with the new cars' rows added
//! new\vehiclelist.zmt                                  the game's list of cars with the new cars' names added
//! new\merged.zmt                                       the game's one record of all cars with the new cars inside
//! ```
//!
//! The game makes its cars from that one record and the list, so a new car is put inside both (its own
//! `vehicleinfo` and `lights` records, which Czft keeps beside the others, are only what it is built from).
//! A car needs all of it at once: its files handed to the game's streamer under the car's own names, its
//! side records asked of the vehicle store, a row in its archive's asset map and a row in the handling table.
//! Rims of the user's own come the same way, from a folder beside (`cars\rims`, Rims.cs):
//!
//! ```text
//! rims\<rim>\<rim>.zdr, <rim>_hi.zdr, <rim>_mid.zdr   its three model files
//! rims\<rim>\rim.txt                                 `title=<its name in the garage>`, `item=<the shop's rim it goes under>`
//! new\vehicles_wheels.zmt                             the wheels' archive's asset map with the new rims' rows added
//! ```
//!
//! Their two records each are in `merged.zmt`; how the garage comes to list them is in `rims.rs`.
//!
//! With a piece missing the game stops (a car listed in a map with no files, a car spawned with no handling
//! row). So a car that is not whole and that no table names is left out alone; with one the tables name, or a
//! hook that does not take, no new car and no changed map is given to the game. Why is kept for the menu.

use std::collections::HashMap;
use std::ffi::CString;
use std::path::Path;
use std::sync::{Mutex, OnceLock};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering::Relaxed};

use crate::cars::hook::{self, Regs};
use crate::cars::{BASE, EXTENSIONS, RAW, RAW_ADD, RAW_METHODS, REGISTER, log, name64, pointer_ok};

/// Builds a request for a record of a store: `(store, description, flag)`.
const REQUEST: usize = 0x1A6_66A0;
const REQUEST_HEAD: [u8; 6] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55];
/// The vehicle records' store: its method table.
const VEHICLES: u64 = 0x63D_F3A0;
/// Makes an empty description, and puts a text in one of its two names (record at +0x10, car at +0x30).
const DESC_INIT: u64 = 0x581_50C0;
const ASSIGN: u64 = 0x79_E350;
/// Loads the handling table from the path in `rcx` (no extension; `.zmt` is added by the game).
const TABLE: usize = 0x1DF_B0A0;
const TABLE_HEAD: [u8; 6] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55];
/// The loose streamer's methods for an entry's 32-bit and 64-bit name.
const NAME32: u64 = 0x2B0;
const NAME64: u64 = 0x2B8;

/// The records asked of the vehicle store. Not `vehicleinfo` nor `lights`: the game takes those from its one
/// record of all cars, and a car asked for apart from it costs every car its high detail.
const RECORDS: [&str; 3] = ["hullinfo", "handlinginfo", "vehicleinfostr"];
/// The game's list of cars and its one record of all cars: their entries' names in the vehicle records archive.
const LIST: u64 = 0xfbdb_cf41_2c1e_487f;
const MERGED: u64 = 0x6c51_5f36_5f7b_df08;
const MODELS: [&str; 3] = ["", "_hi", "_mid"];

struct File {
    path: CString,
    /// The names the game must see; 0 = the streamer's own (the file's name).
    name32: u32,
    name64: u64,
}

/// A rim given to the game: its folder's name, its option's key, the shop's item it goes under, its name in the garage.
pub struct Rim {
    /// Its folder.
    pub dir: std::path::PathBuf,
    pub name: String,
    pub key: u32,
    pub item: u32,
    pub title: String,
}

/// The asset map of the wheels' archive.
const WHEELS: &str = "vehicles_wheels";

/// The user's own rims given to the game.
pub fn rims() -> &'static [Rim] {
    match FOUND.get() {
        Some(Some(found)) if any() => &found.rims,
        _ => &[],
    }
}

struct Found {
    rims: Vec<Rim>,
    cars: Vec<CString>,
    files: Vec<File>,
    /// The changed asset maps: archive name hash -> (type, path).
    maps: HashMap<u64, (u8, CString)>,
    /// The handling table's path without its extension.
    handling: CString,
    /// The one record of all cars for the case that another mod's record is the one in the game: that mod's, with our cars added.
    beside: Option<CString>,
}

static FOUND: OnceLock<Option<Found>> = OnceLock::new();
/// The hooks are in: the changed maps and table may be given to the game.
static ON: AtomicBool = AtomicBool::new(false);
static DONE: AtomicBool = AtomicBool::new(false);
static ORIG32: AtomicU64 = AtomicU64::new(0);
static ORIG64: AtomicU64 = AtomicU64::new(0);
/// streamer index -> the names the game must see.
static NAMES: OnceLock<HashMap<u32, (u32, u64)>> = OnceLock::new();
/// The same for a file given in place of an archive's entry: it keeps the entry's own names.
static SWAPS: std::sync::Mutex<Vec<(u32, u32, u64)>> = std::sync::Mutex::new(Vec::new());
static NAMED: AtomicBool = AtomicBool::new(false);

fn swap_names(index: u32) -> Option<(u32, u64)> {
    let swaps = SWAPS.lock().ok()?;
    swaps.iter().find(|s| s.0 == index).map(|s| (s.1, s.2))
}

/// Puts the two name answers in the loose streamer's method table (once).
///
/// # Safety
/// The game image at `b` is this build and its loose streamer's method table is there.
unsafe fn take_names(b: u64) -> Result<(), String> {
    if NAMED.swap(true, Relaxed) {
        return Ok(());
    }
    // SAFETY: the method table of this build, inside the mapped image.
    unsafe {
        ORIG32.store(*((b + RAW_METHODS + NAME32) as *const u64), Relaxed);
        ORIG64.store(*((b + RAW_METHODS + NAME64) as *const u64), Relaxed);
        hook::patch((b + RAW_METHODS + NAME32) as usize, &(name32_of as *const () as usize as u64).to_le_bytes())
            .and_then(|()| hook::patch((b + RAW_METHODS + NAME64) as usize, &(name64_of as *const () as usize as u64).to_le_bytes()))
            .map_err(|e| e.to_string())
    }
}

/// A loose file at `index` stands for an archive entry with these names: the game must see them.
///
/// # Safety
/// As [`take_names`].
pub unsafe fn name_swap(b: u64, index: u32, name32: u32, name64: u64) -> bool {
    if let Ok(mut swaps) = SWAPS.lock() {
        swaps.push((index, name32, name64));
    }
    // SAFETY: the caller's promise.
    unsafe { take_names(b) }.is_ok()
}

/// The game's 32-bit name hash (lowercase).
pub fn joaat(name: &str) -> u32 {
    let mut h = 0u32;
    for c in name.bytes() {
        h = h.wrapping_add(c.to_ascii_lowercase() as u32);
        h = h.wrapping_add(h << 10);
        h ^= h >> 6;
    }
    h = h.wrapping_add(h << 3);
    h ^= h >> 11;
    h.wrapping_add(h << 15)
}

fn c_path(path: &Path) -> Option<CString> {
    let text = path.to_str().filter(|t| t.is_ascii() && t.len() < 240)?;
    CString::new(text).ok()
}

/// Reads `mods\carloader\new`. True when there are new cars and every piece of every one is there.
pub fn load(dir: &Path) -> bool {
    FOUND.get_or_init(|| read(dir)).is_some()
}

/// Why no new car is given to the game, or a single one is not: a word the menu shows as a sentence (Menu.cs, `carsaid`),
/// and the car (or file) it is about.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Why {
    pub word: &'static str,
    pub about: String,
}

/// Files of a car are not there.
const MISSING: &str = "missing";
/// The tables beside the cars are not there, or are older than the cars.
const TABLES: &str = "tables";
/// A path the game's buffers do not hold.
const PATH: &str = "path";
/// Another mod changed the same place of the game before this one.
const OTHER: &str = "othermod";

static ALL_OFF: Mutex<Option<Why>> = Mutex::new(None);
static ONE_OFF: Mutex<Vec<(u64, Why)>> = Mutex::new(Vec::new());

fn all_off(word: &'static str, about: &str) {
    let mut off = ALL_OFF.lock().unwrap_or_else(|e| e.into_inner());
    if off.is_none() {
        *off = Some(Why { word, about: about.to_string() });
    }
}

fn one_off(car: &str, word: &'static str) {
    ONE_OFF.lock().unwrap_or_else(|e| e.into_inner()).push((name64(car), Why { word, about: car.to_string() }));
}

/// What keeps the new car of that name from coming, or `None`.
pub fn problem(name: u64) -> Option<Why> {
    if let Some((_, why)) = ONE_OFF.lock().unwrap_or_else(|e| e.into_inner()).iter().find(|o| o.0 == name) {
        return Some(why.clone());
    }
    if any() {
        return None;
    }
    Some(ALL_OFF.lock().unwrap_or_else(|e| e.into_inner()).clone().unwrap_or(Why { word: TABLES, about: String::new() }))
}

/// The game knows no model of a new car that was given to it: what is likely behind it.
pub fn unknown(car: &str) -> Why {
    // The game took its list of cars or its one record of all cars from somewhere else than our copies.
    let ours = LIST_GIVEN.load(Relaxed) && MERGED_GIVEN.load(Relaxed);
    Why { word: if ours { TABLES } else { OTHER }, about: car.to_string() }
}

static LIST_GIVEN: AtomicBool = AtomicBool::new(false);
static MERGED_GIVEN: AtomicBool = AtomicBool::new(false);

/// Another mod's file as the program marks it in `with.txt`: its size and a sum of its bytes.
fn mark(file: &Path) -> Option<String> {
    let d = std::fs::read(file).ok().filter(|d| !d.is_empty())?;
    let mut h = 0xcbf2_9ce4_8422_2325u64;
    for w in d.chunks_exact(8) {
        h = (h ^ u64::from_le_bytes(w.try_into().unwrap())).wrapping_mul(0x100_0000_01b3).rotate_left(23);
    }
    Some(format!("{}|{h:016x}", d.len()))
}

/// Another mod's record of all cars: the first `lights_and_vehicleinfo.zmt` under `mods\stream` (NewCar.cs, `OtherRecord`, the same).
fn other_record(mods: &Path) -> Option<std::path::PathBuf> {
    fn walk(dir: &Path, all: &mut Vec<std::path::PathBuf>) {
        for path in std::fs::read_dir(dir).into_iter().flatten().flatten().map(|e| e.path()) {
            if path.is_dir() {
                walk(&path, all);
            } else if path.file_name().and_then(|n| n.to_str()).is_some_and(|n| n.eq_ignore_ascii_case("lights_and_vehicleinfo.zmt")) {
                all.push(path);
            }
        }
    }
    let mut all = Vec::new();
    walk(&mods.join("stream"), &mut all);
    all.into_iter().min_by_key(|p| p.to_string_lossy().to_ascii_lowercase())
}

/// The table made of another mod's file and our cars (`with-<name>.zmt`), if it was made of that file as it is now.
fn made_with(dir: &Path, name: &str, other: Option<&Path>, cars: &[u64], short: bool) -> Option<std::path::PathBuf> {
    let other = other.filter(|o| o.is_file())?;
    let notes = std::fs::read_to_string(dir.join("with.txt")).unwrap_or_default();
    let note = notes.trim_start_matches('\u{feff}').lines().find_map(|l| l.trim().strip_prefix(name)?.strip_prefix('='));
    let ours = dir.join(format!("with-{name}.zmt"));
    let fresh = note.is_some() && note.map(str::to_string) == mark(other) && held(&std::fs::read(&ours).unwrap_or_default(), cars, short).into_iter().all(|h| h);
    log(&format!("new cars: another mod has its own {}: {}", other.display(), if fresh { "ours holds both" } else { "ours was not made with it (open the program: it mends it)" }));
    fresh.then_some(ours)
}

static BESIDE: AtomicU64 = AtomicU64::new(u64::MAX);
static STALE: AtomicBool = AtomicBool::new(false);

/// The loose streamer's own file `name` is being registered: another mod's record of all cars is changed for the one that holds
/// its cars and ours. `Some` is the streamer's index to register instead.
///
/// # Safety
/// This build's image at `b`, its loose streamer `raw` alive; on the game's registration.
pub unsafe fn beside(b: u64, raw: u64, index: u32, name32: u32, name: u64) -> Option<u32> {
    if name != MERGED || !ON.load(Relaxed) {
        return None;
    }
    let Some(path) = FOUND.get()?.as_ref()?.beside.as_ref() else {
        STALE.store(true, Relaxed);
        return None;
    };
    let mut at = BESIDE.load(Relaxed);
    if at == u64::from(index) {
        return None;
    }
    if at == u64::MAX {
        // SAFETY: the streamer's own way to add a file by its path; it takes its own lock.
        at = u64::from(unsafe {
            let add: unsafe extern "C" fn(u64, *const u8, u8, u8) -> u32 = std::mem::transmute((b + RAW_ADD) as usize);
            add(raw, path.as_ptr().cast(), 1, 0xFF) & 0xFFFF
        });
        // SAFETY: as above.
        if at == 0xFFFF || !unsafe { name_swap(b, at as u32, name32, name) } {
            log("new cars: the record that holds both mods' cars could not be given");
            return None;
        }
        BESIDE.store(at, Relaxed);
        log(&format!("new cars: beside another mod's cars: {} (index {at})", path.to_string_lossy()));
    }
    MERGED_GIVEN.store(true, Relaxed);
    Some(at as u32)
}

/// The changed copy of the entry `name` was given to the game.
pub fn given(name: u64) {
    if name == LIST {
        LIST_GIVEN.store(true, Relaxed);
    } else if name == MERGED {
        MERGED_GIVEN.store(true, Relaxed);
    }
}

/// One car's folder as it was found.
struct Folder {
    car: String,
    group: String,
    files: Vec<File>,
    /// What is wrong with it.
    wrong: Option<&'static str>,
}

fn folder(path: &Path, car: String) -> Folder {
    let info = std::fs::read_to_string(path.join("car.txt")).unwrap_or_default();
    let group = info.trim_start_matches('\u{feff}').lines().find_map(|l| l.trim().strip_prefix("group=")).map(|g| g.trim().to_ascii_lowercase()).unwrap_or_default();
    let mut wrong = None;
    if group.is_empty() {
        log(&format!("new cars: {car} has no car.txt with its group"));
        wrong = Some(MISSING);
    }
    let mut files = Vec::new();
    let mut take = |file: std::path::PathBuf, name32: u32, name64: u64| match c_path(&file) {
        _ if !std::fs::metadata(&file).is_ok_and(|m| m.is_file() && m.len() > 0) => {
            log(&format!("new cars: {car} lacks {}", file.display()));
            wrong = Some(MISSING);
        }
        None => {
            log(&format!("new cars: the path is too long or not plain English letters: {}", file.display()));
            wrong = wrong.or(Some(PATH));
        }
        Some(path) => files.push(File { path, name32, name64 }),
    };
    for suffix in MODELS {
        take(path.join(format!("{car}{suffix}.zft")), 0, 0);
    }
    for record in RECORDS {
        let name = format!("{car}/{record}");
        take(path.join(format!("{record}.zmt")), joaat(&name), name64(&name));
    }
    Folder { car, group, files, wrong }
}

/// The names a table holds, of those looked for: 8-byte ones, or 4-byte ones (`short`), each on its own boundary.
fn held(table: &[u8], names: &[u64], short: bool) -> Vec<bool> {
    let mut has = vec![false; names.len()];
    let step = if short { 4 } else { 8 };
    for piece in table.chunks_exact(step) {
        let v = if short { u64::from(u32::from_le_bytes(piece.try_into().unwrap())) } else { u64::from_le_bytes(piece.try_into().unwrap()) };
        if let Some(i) = names.iter().position(|n| *n == v) {
            has[i] = true;
        }
    }
    has
}

/// The rims beside the new cars: each with its files, and what is wrong with it. The tables decide as for the cars: one no
/// table knows is left out alone, one that is named and not whole keeps everything off (`false`).
fn read_rims(dir: &Path) -> (Vec<(Rim, Vec<File>)>, bool) {
    let mut all = Vec::new();
    let mut whole = true;
    let read = |file: &str| std::fs::read(dir.join(file)).unwrap_or_default();
    let (map, merged) = (read(&format!("{WHEELS}.zmt")), read("merged.zmt"));
    let mut there = Vec::new();
    for entry in std::fs::read_dir(dir.with_file_name("rims")).into_iter().flatten().flatten() {
        let path = entry.path();
        let Some(name) = path.file_name().and_then(|n| n.to_str()).map(str::to_ascii_lowercase) else { continue };
        if !path.is_dir() || name.is_empty() || !name.bytes().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'_') {
            continue;
        }
        let info = std::fs::read_to_string(path.join("rim.txt")).unwrap_or_default();
        let value = |key: &str| info.trim_start_matches('\u{feff}').lines().find_map(|l| l.trim().strip_prefix(key)?.strip_prefix('=')).map(str::trim);
        let item = value("item").and_then(|v| u32::from_str_radix(v, 16).ok()).unwrap_or(0);
        let title = value("title").filter(|t| !t.is_empty()).unwrap_or(&name).to_string();
        let files: Vec<File> = MODELS
            .iter()
            .map(|suffix| path.join(format!("{name}{suffix}.zdr")))
            .filter(|f| std::fs::metadata(f).is_ok_and(|m| m.is_file() && m.len() > 0))
            .filter_map(|f| c_path(&f))
            .map(|path| File { path, name32: 0, name64: 0 })
            .collect();
        let names: Vec<u64> = MODELS.iter().map(|suffix| name64(&format!("{name}{suffix}"))).collect();
        let (listed, drawn) = (held(&map, &names, false), held(&merged, &names[..1], false)[0]);
        there.push(name.clone());
        if files.len() < MODELS.len() || item == 0 || !drawn || !listed.iter().all(|l| *l) {
            let named = drawn || listed.iter().any(|l| *l);
            log(&format!("rims: {name} is not whole or not in the tables{}", if named { ", which name it" } else { ": left out (open the program: it mends it)" }));
            if named {
                all_off(TABLES, &name);
                whole = false;
            }
            continue;
        }
        log(&format!("rim: {name}"));
        all.push((Rim { dir: path, key: joaat(&name), name, item, title }, files));
    }
    for name in std::fs::read_to_string(dir.join("rims.txt")).unwrap_or_default().lines().map(str::trim).filter(|n| !n.is_empty()) {
        if !there.iter().any(|t| t == name) {
            log(&format!("rims: the tables name {name}, whose folder is gone"));
            all_off(TABLES, name);
            whole = false;
        }
    }
    all.sort_by(|a, b| a.0.name.cmp(&b.0.name));
    (all, whole)
}

fn read(dir: &Path) -> Option<Found> {
    let (rims, rims_whole) = read_rims(dir);
    let mut folders = Vec::new();
    for entry in std::fs::read_dir(dir).ok()?.flatten() {
        let path = entry.path();
        if !path.is_dir() {
            continue;
        }
        let Some(car) = path.file_name().and_then(|n| n.to_str()).map(str::to_ascii_lowercase) else { continue };
        if car.is_empty() || !car.bytes().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == b'_') {
            log(&format!("new cars: the folder {} is not a car's name: left alone", path.display()));
            continue;
        }
        folders.push(folder(&path, car));
    }
    if folders.is_empty() && rims.is_empty() {
        return None;
    }
    // Which cars each table knows. A car no table knows can be left out alone; one that some table names and that is
    // not whole cannot (the game stops over a listed car with no files), so then no new car is given.
    let long: Vec<u64> = folders.iter().map(|f| name64(&f.car)).collect();
    let short: Vec<u64> = folders.iter().map(|f| u64::from(joaat(&f.car))).collect();
    let mut in_any = vec![false; folders.len()];
    let mut in_all = vec![true; folders.len()];
    for (file, is_short) in [("vehiclelist.zmt", true), ("vehiclehandling.zmt", true), ("merged.zmt", false)] {
        let table = std::fs::read(dir.join(file)).unwrap_or_default();
        if table.is_empty() {
            log(&format!("new cars: {} is not there", dir.join(file).display()));
        }
        for (i, has) in held(&table, if is_short { &short } else { &long }, is_short).into_iter().enumerate() {
            in_any[i] |= has;
            in_all[i] &= has;
        }
    }
    let mut groups: Vec<String> = folders.iter().map(|f| f.group.clone()).filter(|g| !g.is_empty()).collect();
    groups.sort();
    groups.dedup();
    for group in &groups {
        let table = std::fs::read(dir.join(format!("{group}.zmt"))).unwrap_or_default();
        for (i, has) in held(&table, &long, false).into_iter().enumerate() {
            in_any[i] |= has;
            if folders[i].group == *group {
                in_all[i] &= has;
            }
        }
    }
    let mut found = Found { rims: Vec::new(), cars: Vec::new(), files: Vec::new(), maps: HashMap::new(), handling: CString::default(), beside: None };
    let mut used = Vec::new();
    let mut whole = rims_whole;
    // Cars the tables were made with (the program writes their names) whose folder is gone.
    for name in std::fs::read_to_string(dir.join("tables.txt")).unwrap_or_default().lines().map(str::trim).filter(|n| !n.is_empty()) {
        if !folders.iter().any(|f| f.car == name) {
            log(&format!("new cars: the tables name {name}, whose folder is gone"));
            all_off(TABLES, name);
            whole = false;
        }
    }
    for (i, f) in folders.into_iter().enumerate() {
        let wrong = f.wrong.or((!in_all[i]).then_some(TABLES));
        if let Some(word) = wrong {
            if in_any[i] {
                log(&format!("new cars: {} is not whole ({word}) and the tables name it", f.car));
                all_off(word, &f.car);
                whole = false;
            } else {
                log(&format!("new cars: {} is left out ({word}): install it again with the program", f.car));
                one_off(&f.car, word);
            }
            continue;
        }
        let Ok(name) = CString::new(f.car.clone()) else { continue };
        log(&format!("new car: {} (in {})", f.car, f.group));
        found.cars.push(name);
        found.files.extend(f.files);
        if !used.contains(&f.group) {
            used.push(f.group);
        }
    }
    if !rims.is_empty() {
        used.push(WHEELS.to_string());
    }
    let mut marks: Vec<u64> = Vec::new();
    for (rim, files) in rims {
        marks.push(name64(&rim.name));
        found.files.extend(files);
        found.rims.push(rim);
    }
    if whole && found.cars.is_empty() && found.rims.is_empty() {
        return None;
    }
    let zmt = EXTENSIONS.iter().position(|e| *e == "zmt").unwrap_or(11) as u8;
    let maps = used.iter().map(|g| (format!("{g}.zmt"), name64(g))).chain([("vehiclelist.zmt".to_string(), LIST), ("merged.zmt".to_string(), MERGED)]);
    for (file, entry) in maps {
        match c_path(&dir.join(&file)) {
            Some(c) => {
                found.maps.insert(entry, (zmt, c));
            }
            None => {
                all_off(PATH, &file);
                whole = false;
            }
        }
    }
    // Another mod with cars of its own has its own record of all cars and handling table: ours are then the ones made of both.
    // (the handling table of both does no harm when that mod is off: rows no car asks for)
    let mods = dir.ancestors().nth(3).unwrap_or(dir);
    let given = |all: &[u64]| -> Vec<u64> { all.iter().copied().filter(|n| found.cars.iter().any(|c| c.to_str().is_ok_and(|c| name64(c) == *n || u64::from(joaat(c)) == *n))).collect() };
    let (mut long, short) = (given(&long), given(&short));
    long.extend(marks);
    let beside = made_with(dir, "merged", other_record(mods).as_deref(), &long, false).and_then(|p| c_path(&p));
    let handling = made_with(dir, "vehiclehandling", Some(&mods.join("platform").join("data").join("vehiclehandling.zmt")), &short, true);
    found.beside = beside;
    match c_path(&handling.map_or_else(|| dir.join("vehiclehandling"), |p| p.with_extension(""))) {
        Some(c) => found.handling = c,
        None => {
            all_off(PATH, "vehiclehandling");
            whole = false;
        }
    }
    if !whole {
        log("new cars: something is missing, so no new car is given to the game (open the program: it mends them)");
        return None;
    }
    log(&format!("new cars: {} ready, rims: {}", found.cars.len(), found.rims.len()));
    Some(found)
}

/// The changed asset map for the archive entry `name` of type `ty`, once the hooks are in.
pub fn map_for(name: u64, ty: u8) -> Option<&'static CString> {
    if !ON.load(Relaxed) {
        return None;
    }
    let found = FOUND.get()?.as_ref()?;
    // The game registers its one record of all cars before its list of cars. The list is here and our record was never
    // asked for: another mod's stands in its place, without the new cars. A listed car with no record stops the game, so
    // then no new car is given at all.
    if name == LIST && !MERGED_GIVEN.load(Relaxed) {
        ON.store(false, Relaxed);
        all_off(if STALE.load(Relaxed) { TABLES } else { OTHER }, "");
        log("new cars: another mod's record of all cars stands in the place of ours (a \"stream\" folder's lights_and_vehicleinfo.zmt?): no new car is given to the game");
        return None;
    }
    found.maps.get(&name).filter(|m| m.0 == ty).map(|m| &m.1)
}

pub fn any() -> bool {
    ON.load(Relaxed)
}

/// Hooks the game for the new cars. `base`/`size`: the game image, already known to be this build.
///
/// # Safety
/// The game's mapped image, before any of its code runs.
pub unsafe fn install(base: usize, size: usize) {
    if !matches!(FOUND.get(), Some(Some(_))) {
        return;
    }
    // SAFETY: inside the mapped image.
    let known = unsafe { crate::cars::bytes_are(base, size, REQUEST, &REQUEST_HEAD) && crate::cars::bytes_are(base, size, TABLE, &TABLE_HEAD) };
    if !known {
        all_off(OTHER, "");
        log("new cars: the game's code is not where it is known (another mod changed it?): no new car is given to the game");
        return;
    }
    // SAFETY: the game's mapped code, its first bytes checked; no game code has run yet.
    let hooked = unsafe { hook::hook_entry(base + REQUEST, &REQUEST_HEAD, on_request).and_then(|()| hook::hook_entry(base + TABLE, &TABLE_HEAD, on_table)) };
    match hooked {
        Ok(()) => {
            ON.store(true, Relaxed);
            log("new cars: hooked");
        }
        Err(e) => {
            all_off(OTHER, "");
            log(&format!("new cars: the hook failed ({e}): no new car is given to the game"));
        }
    }
}

// Both stand in the streamer's method table, where the game may call them with more than the two
// arguments read here: all four register arguments go on to the game's own method untouched.
unsafe extern "C" fn name32_of(streamer: u64, handle: u64, a3: u64, a4: u64) -> u64 {
    if let Some(n) = NAMES.get().and_then(|n| n.get(&(handle as u32 & 0xFFFF))).filter(|n| n.0 != 0) {
        return u64::from(n.0);
    }
    if let Some(n) = swap_names(handle as u32 & 0xFFFF).filter(|n| n.0 != 0) {
        return u64::from(n.0);
    }
    // SAFETY: the game's own method this one stands in front of, with the caller's arguments.
    unsafe { std::mem::transmute::<usize, unsafe extern "C" fn(u64, u64, u64, u64) -> u64>(ORIG32.load(Relaxed) as usize)(streamer, handle, a3, a4) }
}

unsafe extern "C" fn name64_of(streamer: u64, handle: u64, a3: u64, a4: u64) -> u64 {
    if let Some(n) = NAMES.get().and_then(|n| n.get(&(handle as u32 & 0xFFFF))).filter(|n| n.1 != 0) {
        return n.1;
    }
    if let Some(n) = swap_names(handle as u32 & 0xFFFF).filter(|n| n.1 != 0) {
        return n.1;
    }
    // SAFETY: the game's own method this one stands in front of, with the caller's arguments.
    unsafe { std::mem::transmute::<usize, unsafe extern "C" fn(u64, u64, u64, u64) -> u64>(ORIG64.load(Relaxed) as usize)(streamer, handle, a3, a4) }
}

/// The first request made of the vehicle store: before it, the new cars' files are handed to the loose
/// streamer under their own names and their side records are asked of the same store.
unsafe extern "C" fn on_request(regs: *mut Regs) {
    let b = BASE.load(Relaxed);
    // SAFETY: the trampoline's saved registers, during this call.
    let store = unsafe { (*regs).rcx };
    // SAFETY: a live object's first word is its method table.
    if !pointer_ok(store) || unsafe { *(store as *const u64) } != b + VEHICLES {
        return;
    }
    // SAFETY: the game's own global: the loose streamer, a live object once it is there.
    let raw_there = unsafe {
        let raw = *((b + RAW) as *const u64);
        pointer_ok(raw) && *(raw as *const u64) == b + RAW_METHODS
    };
    // (not there yet: tried again at the store's next request)
    if !raw_there || DONE.swap(true, Relaxed) {
        return;
    }
    let Some(Some(found)) = FOUND.get() else { return };
    if !any() {
        return;
    }
    // SAFETY: the game's own globals and routines of this build, each pointer checked before it is used;
    // called on the game's thread, as the game itself calls them here.
    unsafe {
        let raw = *((b + RAW) as *const u64);
        let add: unsafe extern "C" fn(u64, *const u8, u8, u8) -> u32 = std::mem::transmute((b + RAW_ADD) as usize);
        let register: unsafe extern "C" fn(*mut u32, u32) = std::mem::transmute(b as usize + REGISTER);
        let mut names = HashMap::new();
        let mut added = Vec::new();
        for file in &found.files {
            let index = add(raw, file.path.as_ptr().cast(), 1, 0xFF) & 0xFFFF;
            if index == 0xFFFF {
                log(&format!("new cars: the game could not open {}", file.path.to_string_lossy()));
                if let Some(car) = Path::new(&*file.path.to_string_lossy()).parent().and_then(Path::file_name).and_then(|n| n.to_str()) {
                    one_off(car, MISSING);
                }
                continue;
            }
            names.insert(index, (file.name32, file.name64));
            added.push(index);
        }
        let _ = NAMES.set(names);
        // The records are found by the names the game gives them, not by their files' names.
        if let Err(e) = take_names(b) {
            log(&format!("new cars: the streamer's names could not be set ({e}): nothing registered"));
            return;
        }
        for index in &added {
            let mut out = [0x0FFF_FFFFu32; 4];
            register(out.as_mut_ptr(), *index);
        }
        let init: unsafe extern "C" fn(*mut u64) = std::mem::transmute((b + DESC_INIT) as usize);
        let assign: unsafe extern "C" fn(*mut u64, *const u8) = std::mem::transmute((b + ASSIGN) as usize);
        let request: unsafe extern "C" fn(u64, *mut u64, u8) = std::mem::transmute(b as usize + REQUEST);
        for car in &found.cars {
            for record in RECORDS {
                let Ok(record) = CString::new(record) else { continue };
                let mut desc = [0u64; 24];
                init(desc.as_mut_ptr());
                assign(desc.as_mut_ptr().add(2), record.as_ptr().cast());
                assign(desc.as_mut_ptr().add(6), car.as_ptr().cast());
                request(store, desc.as_mut_ptr(), 0);
            }
        }
        log(&format!("new cars: {} files registered, {} cars asked of the vehicle store", added.len(), found.cars.len()));
    }
}

/// The handling table is about to be loaded: from the copy that has the new cars' rows.
unsafe extern "C" fn on_table(regs: *mut Regs) {
    let Some(Some(found)) = FOUND.get() else { return };
    if !any() {
        return;
    }
    // SAFETY: the trampoline's saved registers; the path is ours and lives as long as the process.
    unsafe { (*regs).rcx = found.handling.as_ptr() as u64 };
    log(&format!("new cars: the handling table is read from {}.zmt", found.handling.to_string_lossy()));
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn short_hashes_are_the_games() {
        assert_eq!(joaat("rancher"), 0x52db_01e0);
        assert_eq!(joaat("Rancher"), 0x52db_01e0);
        assert_eq!(joaat("vehiclehandling"), 0x06d3_d6cf);
    }

    /// Writes a folder of new cars: each car's files, and tables naming `listed`.
    fn cars_in(name: &str, cars: &[&str], listed: &[&str]) -> std::path::PathBuf {
        let dir = std::env::temp_dir().join(format!("carsvimod-test-{name}-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        for car in cars {
            let d = dir.join(car);
            std::fs::create_dir_all(&d).unwrap();
            for f in MODELS.iter().map(|m| format!("{car}{m}.zft")).chain(RECORDS.iter().map(|r| format!("{r}.zmt"))) {
                std::fs::write(d.join(f), "x").unwrap();
            }
            std::fs::write(d.join("car.txt"), "group=suv\r\n").unwrap();
        }
        let shorts: Vec<u8> = listed.iter().flat_map(|c| joaat(c).to_le_bytes()).collect();
        let longs: Vec<u8> = listed.iter().flat_map(|c| name64(c).to_le_bytes()).chain([0; 8]).collect();
        for (f, b) in [("vehiclelist", &shorts), ("vehiclehandling", &shorts), ("merged", &longs), ("suv", &longs)] {
            std::fs::write(dir.join(format!("{f}.zmt")), b).unwrap();
        }
        dir
    }

    #[test]
    fn a_broken_leftover_does_not_take_the_others_with_it() {
        let names = |d: &Path| read(d).map(|f| f.cars.iter().map(|c| c.to_string_lossy().into_owned()).collect::<Vec<_>>());
        let d = cars_in("whole", &["land__"], &["land__"]);
        assert_eq!(names(&d), Some(vec!["land__".to_string()]));
        // an install that was cut short: a folder with no car.txt, in no table
        std::fs::create_dir_all(d.join("half__")).unwrap();
        assert_eq!(names(&d), Some(vec!["land__".to_string()]));
        assert_eq!(problem(name64("half__")).map(|w| w.word), Some(MISSING));
        // a whole car the tables were not made with
        let e = cars_in("late", &["land__", "late__"], &["land__"]);
        assert_eq!(names(&e), Some(vec!["land__".to_string()]));
        assert_eq!(problem(name64("late__")).map(|w| w.word), Some(TABLES));
        // a car the tables name that lost a file: none may go in
        std::fs::remove_file(e.join("land__").join("land___hi.zft")).unwrap();
        assert_eq!(names(&e), None);
        // a car the tables were made with whose folder is gone
        std::fs::write(d.join("tables.txt"), "land__\r\ngone__\r\n").unwrap();
        assert_eq!(names(&d), None);
        let _ = std::fs::remove_dir_all(&d);
        let _ = std::fs::remove_dir_all(&e);
    }
}
