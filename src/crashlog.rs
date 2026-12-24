//! Writes down where the process was when it faulted, in `logs\carsvimod-crash.txt` (the run before is kept
//! as `carsvimod-crash.prev.txt`): the thread, the address, the registers, what the car list did last, and
//! the stack's values with the module each one points into. It only reads; the fault goes on to whoever
//! handles it. A place that faults again and again (a fault the runner expects) is written twice only.

use std::ffi::c_void;
use std::io::Write;
use std::sync::atomic::{AtomicU32, AtomicU64, AtomicUsize, Ordering::Relaxed};

#[repr(C)]
struct Record {
    code: u32,
    flags: u32,
    next: *mut Record,
    address: usize,
    count: u32,
    info: [usize; 15],
}

#[repr(C)]
struct Pointers {
    record: *const Record,
    context: *const u8,
}

unsafe extern "system" {
    fn AddVectoredExceptionHandler(first: u32, handler: unsafe extern "system" fn(*const Pointers) -> i32) -> *mut c_void;
    fn GetModuleHandleExW(flags: u32, address: *const u16, module: *mut usize) -> i32;
    fn GetModuleFileNameW(module: usize, name: *mut u16, size: u32) -> u32;
    fn GetCurrentThreadId() -> u32;
    fn GetCurrentThread() -> isize;
    fn GetThreadDescription(thread: isize, text: *mut *mut u16) -> i32;
    fn IsBadReadPtr(at: *const c_void, size: usize) -> i32;
    fn GetTickCount64() -> u64;
}

/// The game image's base, once the car list knows it: places inside it read "game+offset".
static GAME: AtomicUsize = AtomicUsize::new(0);
/// When the car list last asked the game to make a car, and last seated the player (tick counts; 0 = never).
static MADE: AtomicU64 = AtomicU64::new(0);
static SEATED: AtomicU64 = AtomicU64::new(0);
/// What the car list is in the middle of: 0 nothing, 1 the game's car maker, 2 the seat routine.
static DOING: AtomicU32 = AtomicU32::new(0);
/// A fault is being written down.
static BUSY: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);
/// The places written so far (a place twice at most).
static PLACES: std::sync::Mutex<Vec<(usize, u8)>> = std::sync::Mutex::new(Vec::new());

pub(crate) fn game(base: usize) {
    GAME.store(base, Relaxed);
}

/// The car list is about to call into the game (1 the maker, 2 the seat routine) or is back from it (0).
pub(crate) fn doing(what: u32) {
    DOING.store(what, Relaxed);
    // SAFETY: a system clock read.
    let now = unsafe { GetTickCount64() };
    match what {
        1 => MADE.store(now, Relaxed),
        2 => SEATED.store(now, Relaxed),
        _ => {}
    }
}

static SEEN: AtomicU32 = AtomicU32::new(0);

/// "module+offset" for an address inside a loaded module.
unsafe fn place(at: usize) -> Option<String> {
    let mut module = 0usize;
    // FROM_ADDRESS | UNCHANGED_REFCOUNT
    if unsafe { GetModuleHandleExW(4 | 2, at as *const u16, &mut module) } == 0 || module == 0 {
        return None;
    }
    let mut name = [0u16; 520];
    let n = unsafe { GetModuleFileNameW(module, name.as_mut_ptr(), 520) } as usize;
    let name = String::from_utf16_lossy(&name[..n]);
    let name = name.rsplit(['\\', '/']).next().unwrap_or("").to_owned();
    Some(format!("{name}+{:#x}", at - module))
}

/// As `place`, with the game image named "game" (the runner maps it itself: the system may not know it).
unsafe fn named(at: usize) -> Option<String> {
    let base = GAME.load(Relaxed);
    if base != 0 && at >= base && at - base < 0x0C00_0000 {
        return Some(format!("game+{:#x}", at - base));
    }
    // SAFETY: only asks the system which module holds the address.
    unsafe { place(at) }
}

unsafe extern "system" fn seen(p: *const Pointers) -> i32 {
    // SAFETY: the system's exception pointers.
    unsafe {
        let r = &*(*p).record;
        // Running memory that is not code (8).
        let wild = r.code == 0xc000_0005 && r.count >= 2 && r.info[0] == 8;
        // Any bad read or write, a stack check, a guard's break (not the instructions the runner stands in for: 0xc000001d).
        let fault = matches!(r.code, 0xc000_0005 | 0xc000_0409 | 0x8000_0003);
        if !(wild || fault) || SEEN.load(Relaxed) >= 60 {
            return 0;
        }
        {
            let Ok(mut places) = PLACES.try_lock() else { return 0 };
            match places.iter_mut().find(|(at, _)| *at == r.address) {
                Some((_, n)) if *n >= 2 => return 0,
                Some((_, n)) => *n += 1,
                None => places.push((r.address, 1)),
            }
        }
        // a fault of our own reading below (the test for readable memory raises one inside itself)
        if BUSY.swap(true, Relaxed) {
            return 0;
        }
        SEEN.fetch_add(1, Relaxed);
        let context = (*p).context;
        // CONTEXT (x64): Rsp at 0x98, Rip at 0xf8.
        let rsp = (context.add(0x98) as *const usize).read_unaligned();
        let rip = (context.add(0xf8) as *const usize).read_unaligned();
        let secs = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map_or(0, |d| d.as_secs());
        let now = GetTickCount64();
        let ago = |t: u64| if t == 0 { "never".to_owned() } else { format!("{}ms", now.saturating_sub(t)) };
        let mut text = format!(
            "[{:02}:{:02}:{:02}] fault code={:#x} at={:#x} kind={} target={:#x} rip={:#x} rsp={:#x} thread={}",
            secs / 3600 % 24, secs / 60 % 60, secs % 60, r.code, r.address, r.info[0], r.info[1], rip, rsp, GetCurrentThreadId()
        );
        text += &format!(" car_made_ago={} seated_ago={} in_call={}", ago(MADE.load(Relaxed)), ago(SEATED.load(Relaxed)), DOING.load(Relaxed));
        let mut name: *mut u16 = std::ptr::null_mut();
        if GetThreadDescription(GetCurrentThread(), &mut name) >= 0 && !name.is_null() {
            let mut n = 0;
            while *name.add(n) != 0 && n < 200 {
                n += 1;
            }
            text += &format!(" name={:?}", String::from_utf16_lossy(std::slice::from_raw_parts(name, n)));
        }
        text += &format!(" rip_in={:?}\n ", named(rip));
        // CONTEXT (x64): Rax at 0x78 ... R15 at 0xf0.
        for (i, reg) in ["rax", "rcx", "rdx", "rbx", "rsp", "rbp", "rsi", "rdi", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"].iter().enumerate() {
            text += &format!(" {reg}={:#x}", (context.add(0x78 + 8 * i) as *const usize).read_unaligned());
        }
        text += "\n";
        for i in 0..0x6000 {
            let at = rsp + 8 * i;
            if IsBadReadPtr(at as *const c_void, 8) != 0 {
                break;
            }
            let v = (at as *const usize).read_unaligned();
            if let Some(w) = named(v) {
                text += &format!("  +{:#05x} {v:#x} {w}\n", 8 * i);
            }
        }
        // A fault inside the game: the entities on the stack (kind, model, the model's name and type), which name
        // the thing the game was working on.
        let mut game = 0usize;
        GetModuleHandleExW(6, r.address as *const u16, &mut game);
        if game != 0 && rip.wrapping_sub(game) < 0xa00_0000 {
            let mut had: Vec<usize> = Vec::new();
            for i in 0..0x600 {
                let at = rsp + 8 * i;
                if IsBadReadPtr(at as *const c_void, 8) != 0 { break; }
                let e = (at as *const usize).read_unaligned();
                if e < 0x1_0000_0000 || e & 7 != 0 || had.contains(&e) || IsBadReadPtr(e as *const c_void, 0xa0) != 0 { continue; }
                let vt = (e as *const usize).read_unaligned();
                let kind = ((e + 0x30) as *const u8).read();
                let info = ((e + 0x20) as *const usize).read_unaligned();
                if vt.wrapping_sub(game) >= 0xa00_0000 || !(1..=6).contains(&kind) || info & 7 != 0 || IsBadReadPtr(info as *const c_void, 0x150) != 0 { continue; }
                let ivt = (info as *const usize).read_unaligned();
                if ivt.wrapping_sub(game) >= 0xa00_0000 { continue; }
                had.push(e);
                text += &format!("  entity +{:#05x} {e:#x} kind={kind} vt=game+{:#x} model={:#x} info={info:#x} info_vt=game+{:#x} name={:#018x} type={} frag={:#x}\n",
                    8 * i, vt - game, ((e + 0x9c) as *const u32).read_unaligned(), ivt - game, ((info + 0x60) as *const u64).read_unaligned(),
                    ((info + 0x99) as *const u8).read() & 7, ((info + 0x140) as *const usize).read_unaligned());
            }
            let b = (context.add(0xf0) as *const usize).read_unaligned();
            if IsBadReadPtr(b as *const c_void, 0x80) == 0 {
                text += "  r15:";
                for k in 0..16 { text += &format!(" {:016x}", ((b + 8 * k) as *const u64).read_unaligned()); }
                text += "\n";
            }
        }
        let path = crate::root().join("logs").join("carsvimod-crash.txt");
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(path) {
            let _ = f.write_all(text.as_bytes());
        }
        BUSY.store(false, Relaxed);
    }
    0
}

pub(crate) fn start() {
    let logs = crate::root().join("logs");
    let now = logs.join("carsvimod-crash.txt");
    if std::fs::metadata(&now).is_ok_and(|m| m.len() > 0) {
        let _ = std::fs::rename(&now, logs.join("carsvimod-crash.prev.txt"));
    }
    // SAFETY: a handler of the right shape, kept for the life of the process; it only reads.
    unsafe { AddVectoredExceptionHandler(1, seen) };
}
