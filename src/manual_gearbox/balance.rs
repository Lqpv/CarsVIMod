//! The car's balance, set live from the menu's "Balance" pages, each model's kept for itself, so that it can
//! be driven on its two side wheels.
//!
//! The game moves a car in small steps ([`SOLVED`]'s caller): each gathers what the wheels do to the body (a push
//! and a turn, about the centre of gravity), then moves it. Every figure here acts in that step, for the player's
//! car alone; the model's own figures are never written.
//!
//! - Weight (height, fore and aft, side): the turn is worked out again about the place the weight is wanted at
//!   ([`moved_turn`]), and the difference is given to the car by the game's own function ([`GIVE`]). (The centre
//!   the body's bounds keep cannot be written: the game puts its own back while the car moves. Nor is it enough to
//!   write the step's sum: while driving, the pushes go straight to the body, and the sum is not read.)
//! - Tyres: the game takes grip from a tyre as it leans from the ground's normal ([`LEAN`]: 1 less 3.2 times
//!   (1 - cos of the angle): half gone at 30 degrees, nearly all at 45); the angle it is given is made smaller.
//!   The grip itself is scaled where the step keeps it ([`GRIP_CALL`]).
//! - Springs, dampers, anti-roll bars: what their functions go by is scaled, front and rear apart. Springs are
//!   stiffened about the place the car rests at, so its height stays.
//! - Differentials: a locked one makes its wheels turn as one after each step ([`locked`]).
//! - Catching with the steering ([`catching`]): the game lets the tyres' side push turn the body about its length far
//!   less than it would (a car hardly rolls over in a corner), so on two wheels steering to the low side does little
//!   to stand the car up again. The rest of that turn is given back, for that way alone.
//! - The game's own help ([`HELP`]) can be put off: it turns a car it takes for stuck, or whose wheels are all off
//!   the ground, over with the steering, as if it lay on its roof.
//!
//! What the car does is written to `logs\carsvimod-balance.txt` while it leans or corners hard, with
//! `CARSVIMOD_BALANCE_LOG=1`.

use super::hook::Regs;
use super::{drive, base, car_of, ms, peek, pointer_ok};
use std::cell::Cell;
use std::collections::BTreeMap;
use std::fmt::Write as _;
use std::sync::{LazyLock, Mutex};
use std::sync::atomic::{AtomicBool, AtomicI32, AtomicU8, AtomicU32, AtomicU64, Ordering::Relaxed};

/// The grip a leaning tyre keeps: the wheel in rcx, the angle in xmm1.
const LEAN: u64 = 0x51D_64B0;
const LEAN_HEAD: [u8; 6] = [0x41, 0x56, 0x56, 0x57, 0x55, 0x53];
/// The next call of [`LEAN`]'s caller, once it has kept the result: that place less 0x5c in r9.
const GRIP_CALL: u64 = 0x51D_5F43;
const GRIP_CALLED: u64 = 0x51D_6360;
/// The suspension's step of one car: its drivetrain in rcx.
const AXLES: u64 = 0x519_3320;
const AXLES_HEAD: [u8; 8] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55, 0x41, 0x54];
/// A spring's force: the suspension in rcx, how far it is pressed in xmm1.
const SPRING: u64 = 0x519_3D10;
const SPRING_HEAD: [u8; 5] = [0x56, 0x48, 0x83, 0xEC, 0x50];
/// A damper's force: the suspension in rcx, how fast it moves in xmm2 (above zero: being pressed).
const DAMPER: u64 = 0x519_3DD0;
const DAMPER_HEAD: [u8; 9] = [0x56, 0x57, 0x48, 0x81, 0xEC, 0x88, 0x00, 0x00, 0x00];
/// The anti-roll bar between two wheels: its strength in xmm0, one suspension's force in rdx.
const ROLL_BAR: u64 = 0x519_3F70;
const ROLL_BAR_HEAD: [u8; 8] = [0xC5, 0xE8, 0x57, 0xD2, 0xC5, 0xF8, 0x2E, 0xC2];
/// In the step of a car's motion, both with its drivetrain in rcx: right after the wheels' speeds are set, and
/// last of all (a jump, not a call), with the push and the turn complete.
const SPUN_CALL: u64 = 0x26_FBAD;
const SPUN_CALLED: u64 = 0x538_0D60;
const SOLVED_CALL: u64 = 0x26_FECE;
const SOLVED: u64 = 0x519_1070;
/// In the same step, the differentials in full ([`on_differentials`]).
const DIFFS_CALL: u64 = 0x26_FB39;
const DIFFS: u64 = 0x52D_7740;
/// The driver's help for a car in the air or stuck: the entity in rcx; then three places it may put a mark in.
const HELP_CALL: u64 = 0x518_CA21;
const HELP: u64 = 0x2D_3C40;
/// Where a tyre's side push is taken to act, for the turn of the car: the wheel, the car's place (its right, ahead, up
/// and centre, 16 bytes each), two pushes, where the tyre meets the road; then that place from the car's centre
/// in its own axes, for rolling and for pitching. For rolling the game lifts it toward the centre.
const PLACE_CALL: u64 = 0x50A_52ED;
const PLACE: u64 = 0x1E_9D80;
type Place = unsafe extern "C" fn(u64, u64, u64, u64, u64, u64, u64, u64);
type Help = unsafe extern "C" fn(u64, u64, u64, u64);
/// Gives a car a push and a turn (world, times the step's time): its drivetrain in rcx, then the two. To the body
/// itself, or to the step's own motion where there is none.
const GIVE: u64 = 0x519_4B30;
const GIVE_HEAD: [u8; 8] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55, 0x41, 0x54];
type Give = unsafe extern "C" fn(u64, *const Vector, *const Vector);
#[repr(C, align(16))]
struct Vector([f32; 4]);
/// The entity of a script's two words, and ENTITY::GET_ENTITY_MODEL (those words -> its model's name hash).
const ENTITY_OF: u64 = 0xC5_1680;
const ENTITY_OF_HEAD: [u8; 6] = [0x56, 0x48, 0x83, 0xEC, 0x20, 0xE8];
const ENTITY_MODEL: u64 = 0x3C0_A460;

/// The figures' names, in the file and (after `bal`) in the menu's state; places in [`VALUES`].
const NAMES: [&str; COUNT] = [
    "cg", "fore", "side", "lean", "gripf", "gripr", "springf", "springr", "bumpf", "bumpr", "rebf", "rebr", "rollf", "rollr", "difff", "diffr", "diffc", "help", "catch",
];
pub(crate) const COUNT: usize = 19;
const CG: usize = 0;
const FORE: usize = 1;
const SIDE: usize = 2;
const LEANING: usize = 3;
/// These six are the front's; the rear's is the next.
const GRIP: usize = 4;
const SPRINGS: usize = 6;
const BUMP: usize = 8;
const REBOUND: usize = 10;
const ROLL: usize = 12;
const DIFF: usize = 14;
const CENTRE: usize = 16;
const HELPING: usize = 17;
const CATCH: usize = 18;
/// How far the game lifts the place of a side push (m), for a wheel not seen yet: as on the shas.
const LIFTED: f32 = 0.59;
/// Centimetres (up, forward, right), then percent of the car's own (of what the lean takes, for [`LEANING`]), then
/// 1 for a locked differential (front, rear, between them), then 1 for the game's own help,
/// then percent of what the game takes from the steering's catch.
const STOCK: [i32; COUNT] = [0, 0, 0, 0, 100, 100, 100, 100, 100, 100, 100, 100, 100, 100, 0, 0, 0, 1, 0];
const RANGE: [(i32, i32); COUNT] = [
    (-40, 100), (-60, 60), (-40, 40), (0, 100), (50, 200), (50, 200), (40, 250), (40, 250), (20, 400), (20, 400), (20, 400), (20, 400), (0, 400), (0, 400),
    (0, 1), (0, 1), (0, 1), (0, 1), (0, 100),
];
const STEP: [i32; COUNT] = [5, 5, 5, 10, 5, 5, 10, 10, 10, 10, 10, 10, 10, 10, 1, 1, 1, 1, 10];
static VALUES: [AtomicI32; COUNT] = [const { AtomicI32::new(0) }; COUNT];

static HOOKED: AtomicU8 = AtomicU8::new(0);
/// Whether the player's car and its figures are known.
static OURS: AtomicBool = AtomicBool::new(false);
/// The entity of the player's car.
static CAR: AtomicU64 = AtomicU64::new(0);
/// Its model's name hash, and whether it runs on three wheels or more.
static MODEL: AtomicU64 = AtomicU64::new(0);
static WHEELED: AtomicBool = AtomicBool::new(false);
/// Each model's figures.
static KEPT: Mutex<BTreeMap<u64, Kept>> = Mutex::new(BTreeMap::new());
/// How far the game lifted each wheel's side push last (f32 bits, m; below zero: not seen yet).
static LIFTS: [AtomicU32; 8] = [const { AtomicU32::new(UNSEEN) }; 8];
const UNSEEN: u32 = (-1.0f32).to_bits();
static ASKED_AT: AtomicU64 = AtomicU64::new(0);
static WHEELS: [AtomicU64; 8] = [const { AtomicU64::new(0) }; 8];
static SEEN_AT: AtomicU64 = AtomicU64::new(0);
/// For the page: the lean now (degrees), the time on two side wheels now and the longest (ms).
static LEANS: AtomicI32 = AtomicI32::new(0);
static ON_TWO: AtomicU64 = AtomicU64::new(0);
static BEST: AtomicU32 = AtomicU32::new(0);
/// The wheels' push on the body, sideways and up (f32 bits, g), and the steps it was changed in.
static PUSH: [AtomicU32; 2] = [const { AtomicU32::new(0) }; 2];
static SOLVES: AtomicU32 = AtomicU32::new(0);
/// The turn about the car's length in the last step, by the game and by the moved weight (f32 bits, metres: over
/// the car's weight), and whether that step gave to the body itself.
static ROLLS: [AtomicU32; 2] = [const { AtomicU32::new(0) }; 2];
static TO_BODY: AtomicBool = AtomicBool::new(false);
/// How fast the body rolls (f32 bits, rad/s), and since the last line: the roll the step's turns gave it, and the
/// one the game's other forces did. What it gained beyond the two is a push from elsewhere.
static ROLLING: AtomicU32 = AtomicU32::new(0);
static GIVEN: [AtomicU32; 2] = [const { AtomicU32::new(0) }; 2];
/// The times the game's help was kept off the car since the last line.
static HELD: AtomicU32 = AtomicU32::new(0);
/// The last step's turn by [`catching`] (f32 bits, metres).
static CAUGHT: AtomicU32 = AtomicU32::new(0);
static LOGGED_AT: AtomicU64 = AtomicU64::new(0);
/// `CARSVIMOD_BALANCE_LOG=1`: what the car does in a file, twenty times a second (it grows with no end).
static LOG: LazyLock<bool> = LazyLock::new(|| std::env::var("CARSVIMOD_BALANCE_LOG").is_ok_and(|v| v == "1"));
static LINES: Mutex<String> = Mutex::new(String::new());

/// The suspensions of the car this thread is stepping: how many, each one's object, which are the front's (bits),
/// and where the step keeps their entries.
#[derive(Clone, Copy)]
struct Axles {
    count: usize,
    of: [u64; 8],
    front: u8,
    entries: u64,
}
const NO_AXLES: Axles = Axles { count: 0, of: [0; 8], front: 0, entries: 0 };

thread_local! {
    static AXLES_NOW: Cell<Axles> = const { Cell::new(NO_AXLES) };
    /// The end (0 front, 1 rear) of the wheel [`on_lean`] saw last, if it is the player's.
    static WHEEL_END: Cell<Option<usize>> = const { Cell::new(None) };
}

fn value(i: usize) -> i32 {
    VALUES[i].load(Relaxed)
}

/// Whether the car is driven now (for the page).
fn acts() -> bool {
    OURS.load(Relaxed) && ms() < SEEN_AT.load(Relaxed) + 1000
}

/// 0 for a front wheel, 1 for a rear one: the game lists the front ones first (see drive.rs).
fn end_of(wheel: usize) -> usize {
    usize::from(wheel >= 2)
}

/// # Safety
/// `at` is a place the hooked function itself reads.
unsafe fn raw<T: Copy>(at: u64) -> T {
    // SAFETY: the caller's promise.
    unsafe { (at as *const T).read_unaligned() }
}

/// The data and the step's state of a drivetrain, if it is the player's car's and that one is ours.
///
/// # Safety
/// `drivetrain` is what the game gave a function of its own that works on one.
unsafe fn mine(drivetrain: u64) -> Option<(u64, u64)> {
    let car = CAR.load(Relaxed);
    if car == 0 || !OURS.load(Relaxed) || !pointer_ok(drivetrain) {
        return None;
    }
    // SAFETY: the caller's promise; each pointer is one the game's step goes by.
    unsafe {
        let (data, state) = (raw::<u64>(drivetrain + 8), raw::<u64>(drivetrain + 0x10));
        if !pointer_ok(data) || !pointer_ok(state) || !(3..=8).contains(&raw::<i32>(data + 0x64)) {
            return None;
        }
        let wheel = raw::<u64>(data + 0x2e8);
        (pointer_ok(wheel) && raw::<u64>(wheel + 0x1160) == car).then_some((data, state))
    }
}

/// The angle a tyre is to be judged by, with this much of the lost grip kept (percent).
fn eased(angle: f32, kept: i32) -> f32 {
    angle * (100 - kept.clamp(0, 100)) as f32 / 100.0
}

unsafe extern "C" fn on_lean(regs: *mut Regs) {
    // SAFETY: the trampoline's registers.
    let wheel = unsafe { (*regs).rcx };
    let at = if wheel == 0 || !OURS.load(Relaxed) { None } else { WHEELS.iter().position(|w| w.load(Relaxed) == wheel) };
    WHEEL_END.with(|e| e.set(at.map(end_of)));
    if at.is_none() || value(LEANING) == 0 {
        return;
    }
    // SAFETY: the function's float argument.
    unsafe {
        let angle = super::hook::saved_xmm_f32(regs, 1);
        if angle.is_finite() {
            super::hook::set_saved_xmm_f32(regs, 1, eased(angle, value(LEANING)));
        }
    }
}

unsafe extern "C" fn on_grip(regs: *mut Regs) {
    let Some(end) = WHEEL_END.with(Cell::take) else { return };
    let percent = value(GRIP + end);
    if percent == 100 {
        return;
    }
    // SAFETY: the caller has just written it there (r9 is its block + 0x34, the figure at + 0x90).
    unsafe {
        let at = (*regs).r9 + 0x5c;
        let v = raw::<f32>(at);
        if v.is_finite() {
            (at as *mut f32).write_unaligned(v * percent as f32 / 100.0);
        }
    }
}

unsafe extern "C" fn on_axles(regs: *mut Regs) {
    let mut now = NO_AXLES;
    // SAFETY: the function's own argument, and what it reads itself.
    unsafe {
        if let Some((data, state)) = mine((*regs).rcx) {
            now.count = raw::<i32>(data + 0x60).clamp(0, 8) as usize;
            now.entries = state + 0x370;
            for i in 0..now.count {
                now.of[i] = raw(state + 0x358 + 0x28 * i as u64);
            }
            for wheel in 0..raw::<i32>(data + 0x64) as usize {
                let i = raw::<u32>(data + 0x398 + 4 * wheel as u64);
                if i < 8 && end_of(wheel) == 0 {
                    now.front |= 1 << i;
                }
            }
        }
    }
    AXLES_NOW.with(|a| a.set(now));
}

/// The end of the suspension `object` of the player's car, when that is what this thread is stepping.
fn suspension_end(object: u64) -> Option<usize> {
    let a = AXLES_NOW.with(Cell::get);
    a.of[..a.count].iter().position(|o| *o == object).map(|i| usize::from(a.front >> i & 1 == 0))
}

/// How far a spring is to count as pressed: about the place it rests at, so that the car keeps its height.
fn pressed(is: f32, rest: f32, percent: i32) -> f32 {
    let k = percent as f32 / 100.0;
    // (a softer one still lets go of the wheel where the car's own does)
    if k < 1.0 && is < rest { is } else { (rest + k * (is - rest)).max(0.0) }
}

unsafe extern "C" fn on_spring(regs: *mut Regs) {
    // SAFETY: the function's arguments; the suspension's resting place is read by it too.
    unsafe {
        let object = (*regs).rcx;
        let Some(percent) = suspension_end(object).map(|e| value(SPRINGS + e)).filter(|p| *p != 100) else { return };
        let (is, rest) = (super::hook::saved_xmm_f32(regs, 1), raw::<f32>(object + 0x3c));
        if is.is_finite() && rest.is_finite() && rest > 0.0 {
            super::hook::set_saved_xmm_f32(regs, 1, pressed(is, rest, percent));
        }
    }
}

unsafe extern "C" fn on_damper(regs: *mut Regs) {
    // SAFETY: the function's arguments.
    unsafe {
        let Some(end) = suspension_end((*regs).rcx) else { return };
        let speed = super::hook::saved_xmm_f32(regs, 2);
        scale(regs, 2, value(if speed > 0.0 { BUMP } else { REBOUND } + end));
    }
}

unsafe extern "C" fn on_roll_bar(regs: *mut Regs) {
    let a = AXLES_NOW.with(Cell::get);
    // SAFETY: the function's arguments.
    unsafe {
        let i = (*regs).rdx.wrapping_sub(a.entries) / 0x28;
        if a.count != 0 && (i as usize) < a.count {
            scale(regs, 0, value(ROLL + usize::from(a.front >> i & 1 == 0)));
        }
    }
}

/// # Safety
/// `regs` as the trampoline gave it.
unsafe fn scale(regs: *mut Regs, n: usize, percent: i32) {
    if percent == 100 {
        return;
    }
    // SAFETY: the caller's promise.
    unsafe {
        let v = super::hook::saved_xmm_f32(regs, n);
        if v.is_finite() {
            super::hook::set_saved_xmm_f32(regs, n, v * percent as f32 / 100.0);
        }
    }
}

/// One part of the drivetrain whose wheels turn together: its end, inertia and speed.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Turning {
    end: usize,
    inertia: f32,
    speed: f32,
}

/// The speeds with these differentials locked (front, rear, the one between them): each lock leaves what its parts
/// carry as it was. An open differential's two sides move alike with their shaft.
fn locked(parts: &mut [Turning], front: bool, rear: bool, between: bool) {
    let sums = |parts: &[Turning], end: usize| {
        let of = parts.iter().filter(|p| p.end == end);
        of.fold((0.0f32, 0.0f32), |(i, m), p| (i + p.inertia, m + p.inertia * p.speed))
    };
    for (end, on) in [(0, front), (1, rear)] {
        let (inertia, carried) = sums(parts, end);
        if on && inertia > 0.0 {
            parts.iter_mut().filter(|p| p.end == end).for_each(|p| p.speed = carried / inertia);
        }
    }
    let ((fi, fm), (ri, rm)) = (sums(parts, 0), sums(parts, 1));
    if between && fi > 0.0 && ri > 0.0 {
        let one = (fm + rm) / (fi + ri);
        for p in parts {
            p.speed += one - if p.end == 0 { fm / fi } else { rm / ri };
        }
    }
}

unsafe extern "C" fn on_spun(regs: *mut Regs) {
    let [front, rear, between] = [DIFF, DIFF + 1, CENTRE].map(|i| value(i) != 0);
    if !(front || rear || between) {
        return;
    }
    // SAFETY: the game's own argument; the wheels' groups (0x70 bytes each) are what the step has just gone through.
    unsafe {
        let Some((data, state)) = mine((*regs).rcx) else { return };
        let groups = raw::<u32>(state + 0x6c4).min(8);
        let count = raw::<i32>(data + 0x64) as usize;
        let group = |wheel: usize| raw::<u32>(state + 0x1320 + 4 * wheel as u64);
        let entry = |g: u32| state + 0x6d0 + 0x70 * u64::from(g);
        let mut of = [0u32; 8];
        let mut parts = [Turning { end: 0, inertia: 0.0, speed: 0.0 }; 8];
        let (mut n, mut drives) = (0, [false; 2]);
        for wheel in 0..count {
            let g = group(wheel);
            if g >= groups || of[..n].contains(&g) {
                continue;
            }
            let (inertia, share, speed) = (raw::<f32>(entry(g) + 4), raw::<f32>(entry(g) + 8), raw::<f32>(entry(g) + 0x14));
            if !(inertia > 0.0 && inertia.is_finite() && speed.is_finite()) {
                return;
            }
            drives[end_of(wheel)] |= share > 0.0;
            of[n] = g;
            parts[n] = Turning { end: end_of(wheel), inertia, speed };
            n += 1;
        }
        // (an axle the engine does not turn has no differential)
        locked(&mut parts[..n], front && drives[0], rear && drives[1], between && drives[0] && drives[1]);
        for i in 0..n {
            for at in [0x14, 0x18] {
                ((entry(of[i]) + at) as *mut f32).write_unaligned(parts[i].speed);
            }
        }
        for wheel in 0..count {
            let Some(i) = of[..n].iter().position(|g| *g == group(wheel)) else { continue };
            let turning = raw::<u64>(state + 0x1270 + 8 * wheel as u64);
            if pointer_ok(turning) {
                ((turning + 0x14) as *mut f32).write_unaligned(parts[i].speed);
            }
        }
    }
}

fn dot(a: [f32; 3], b: [f32; 3]) -> f32 {
    a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
}

/// The turn about a centre moved by `by`, of forces whose turn about the old one is `turn` and whose sum is `push`.
fn moved_turn(turn: [f32; 3], push: [f32; 3], by: [f32; 3]) -> [f32; 3] {
    [
        turn[0] - (by[1] * push[2] - by[2] * push[1]),
        turn[1] - (by[2] * push[0] - by[0] * push[2]),
        turn[2] - (by[0] * push[1] - by[1] * push[0]),
    ]
}

/// The turn about the car's length (ahead) to give back on two side wheels, over the car's weight: `right` and `up`
/// are how far the car's own right and up point up, `side` and `lift` the wheels' push along them. Only a push
/// toward the low side counts, which stands the car up; none under a small lean. `arm`: what the game took away.
fn catching(right: f32, up: f32, side: f32, lift: f32, arm: f32) -> f32 {
    let (low, size) = (if right < 0.0 { 1.0 } else { -1.0 }, right.hypot(up));
    if size < 0.5 || up <= 0.0 {
        return 0.0;
    }
    let (sin, cos) = (right.abs() / size, up / size);
    // The push along the road, over the car's low side when negative.
    let along = (-low * side * cos - lift * sin).clamp(-1.2, 0.0);
    let fade = ((sin.asin().to_degrees() - 12.0) / 10.0).clamp(0.0, 1.0);
    low * along * arm * cos * fade
}

/// Where the car stands on wheels of one side alone: how far the game lifts their side pushes (m).
fn one_sided(state: u64) -> Option<f32> {
    let down = peek::<[u8; 8]>(state + 0x1428).unwrap_or_default();
    let (mut sides, mut arm, mut n) = (0u8, 0.0, 0.0);
    for i in (0..8).filter(|i| down[*i] == 1) {
        let wheel = WHEELS[i].load(Relaxed);
        if wheel != 0 {
            sides |= 1 << (peek::<u8>(wheel + 0x1198).unwrap_or(0) >> 1 & 1);
            let lifted = f32::from_bits(LIFTS[i].load(Relaxed));
            arm += if lifted < 0.0 { LIFTED } else { lifted };
            n += 1.0;
        }
    }
    (sides == 1 || sides == 2).then(|| arm / n)
}

/// In place of [`PLACE`]'s call: the game's own, then how far it lifted the push.
#[allow(clippy::too_many_arguments)]
unsafe extern "C" fn on_place(wheel: u64, car: u64, a: u64, b: u64, meets: u64, roll: u64, pitch: u64, c: u64) {
    // SAFETY: the game's own call, with its own arguments; what is read is what it has just read and written.
    unsafe {
        std::mem::transmute::<usize, Place>((base() + PLACE) as usize)(wheel, car, a, b, meets, roll, pitch, c);
        if wheel == 0 || !OURS.load(Relaxed) {
            return;
        }
        if let Some(i) = WHEELS.iter().position(|w| w.load(Relaxed) == wheel) {
            let (meets, centre) = (raw::<[f32; 3]>(meets), raw::<[f32; 3]>(car + 0x30));
            let own = dot(raw(car + 0x20), std::array::from_fn(|i| meets[i] - centre[i]));
            let lifted = raw::<f32>(roll + 8) - own;
            if lifted.is_finite() {
                LIFTS[i].store(lifted.clamp(0.0, 1.5).to_bits(), Relaxed);
            }
        }
    }
}

unsafe extern "C" fn on_solved(regs: *mut Regs) {
    // SAFETY: the game's own argument, and the step's own state, which the caller is done with.
    unsafe {
        let Some((data, state)) = mine((*regs).rcx) else { return };
        let push = raw::<[f32; 3]>(state + 0x10);
        let [right, ahead, up] = [0x220, 0x230, 0x240].map(|at| raw::<[f32; 3]>(state + at));
        let weight = raw::<f32>(data + 0x7c) * raw::<f32>(data + 0x48) * 9.81;
        let [cg, fore, side] = [CG, FORE, SIDE].map(|i| value(i) as f32 / 100.0);
        let by = std::array::from_fn(|i| right[i] * side + ahead[i] * fore + up[i] * cg);
        let mut turn = moved_turn([0.0; 3], push, by);
        let mut caught = 0.0;
        let arm = if weight > 0.0 && value(CATCH) > 0 { one_sided(state) } else { None };
        if let Some(arm) = arm {
            caught = catching(right[2], up[2], dot(push, right) / weight, dot(push, up) / weight, arm) * value(CATCH) as f32 / 100.0;
            turn = std::array::from_fn(|i| turn[i] + ahead[i] * caught * weight);
        }
        CAUGHT.store(caught.to_bits(), Relaxed);
        if weight > 0.0 {
            PUSH[0].store((dot(push, right) / weight).to_bits(), Relaxed);
            PUSH[1].store((dot(push, up) / weight).to_bits(), Relaxed);
            ROLLS[0].store((dot(raw(state + 0x20), ahead) / weight).to_bits(), Relaxed);
            ROLLS[1].store((dot(turn, ahead) / weight).to_bits(), Relaxed);
            let body = raw::<u64>((*regs).rcx) != 0;
            TO_BODY.store(body, Relaxed);
            if body {
                ROLLING.store(dot(raw(state + 0x210), ahead).to_bits(), Relaxed);
                add(&GIVEN[0], (dot(raw(state + 0x20), ahead) + dot(turn, ahead)) * raw::<f32>(data + 0xb4));
                add(&GIVEN[1], dot(raw(data + 0x110), ahead) * raw::<f32>(data + 0x48));
            }
        }
        if ((cg, fore, side) != (0.0, 0.0, 0.0) || caught != 0.0) && turn.iter().all(|v| v.is_finite()) {
            // The same call the wheels' own pushes are given by, a moment before in this very step.
            let give = std::mem::transmute::<usize, Give>((base() + GIVE) as usize);
            give((*regs).rcx, &Vector([0.0; 4]), &Vector([turn[0], turn[1], turn[2], 0.0]));
            SOLVES.fetch_add(1, Relaxed);
        }
    }
}

fn add(sum: &AtomicU32, by: f32) {
    sum.store((f32::from_bits(sum.load(Relaxed)) + by).to_bits(), Relaxed);
}

/// In place of [`HELP`]'s call.
unsafe extern "C" fn on_help(car: u64, a: u64, b: u64, c: u64) {
    if value(HELPING) == 0 && WHEELED.load(Relaxed) && car != 0 && car == CAR.load(Relaxed) && OURS.load(Relaxed) {
        HELD.fetch_add(1, Relaxed);
        return;
    }
    // SAFETY: the game's own call, with its own arguments.
    unsafe { std::mem::transmute::<usize, Help>((base() + HELP) as usize)(car, a, b, c) }
}

/// A whole balance: the figures, which wheels drive the car (`drive.rs`'s numbers; 0 its own), and whether it has
/// the game's own drift setup ([`KIT_PARTS`]); and the backward slide's helpers, where not as menu.ini has them for
/// every car.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Setup {
    v: [i32; COUNT],
    drive: u8,
    drift: bool,
    slide: Option<bool>,
}
const OWN: Setup = Setup { v: STOCK, drive: drive::STOCK, drift: false, slide: None };

/// The balance in use's own word on the backward slide's helpers: 0 none (as for every car), 1 off, 2 on.
static SLIDE: AtomicU8 = AtomicU8::new(0);

pub(crate) fn slide() -> Option<bool> {
    match SLIDE.load(Relaxed) {
        0 => None,
        n => Some(n == 2),
    }
}

fn put_slide(slide: Option<bool>) {
    SLIDE.store(slide.map_or(0, |on| 1 + u8::from(on)), Relaxed);
}

/// The menu's switch; `every`: how it is for every car. Whether there was a car to keep it for.
pub(crate) fn turn_slide(every: bool) -> bool {
    let on = !slide().unwrap_or(every);
    has_car() && with_kept(|k| k.edit(Setup { slide: (on != every).then_some(on), ..current() })).is_some()
}

/// One model's: the balance in use, those the user saved with a name, and the last changes not saved yet (kept
/// while another is on) with the name of the one they began from ("": the car's own).
#[derive(Clone, Debug, PartialEq)]
struct Kept {
    now: Setup,
    saved: Vec<(String, Setup)>,
    draft: Option<Setup>,
    from: String,
    /// What the car had where the drift setup's parts went, to be put back.
    parts: Option<[u32; PARTS]>,
}
const NONE_KEPT: Kept = Kept { now: OWN, saved: Vec::new(), draft: None, from: String::new(), parts: None };

/// The most a car can have, and a name's longest (characters).
const MOST: usize = 30;
pub(crate) const NAME_MOST: usize = 24;

impl Kept {
    /// The saved one in use, or that the changes in use began from.
    fn chosen(&self) -> Option<usize> {
        self.saved.iter().position(|(_, s)| *s == self.now).or_else(|| {
            (self.now != OWN).then(|| self.saved.iter().position(|(n, _)| *n == self.from)).flatten()
        })
    }

    /// Whether the one in use is neither the car's own nor a saved one.
    fn changed(&self) -> bool {
        self.now != OWN && !self.saved.iter().any(|(_, s)| *s == self.now)
    }

    /// The user changed something: `new` is in use.
    fn edit(&mut self, new: Setup) {
        if !self.changed() {
            self.from = self.saved.iter().find(|(_, s)| *s == self.now).map_or(String::new(), |(n, _)| n.clone());
        }
        self.now = new;
        self.draft = self.changed().then_some(new);
    }

    /// The next one: the car's own, the saved ones, and the changes not saved.
    fn turn(&mut self, dir: i32) {
        let all: Vec<Setup> = std::iter::once(OWN).chain(self.saved.iter().map(|(_, s)| *s)).chain(self.draft).collect();
        let at = all.iter().position(|s| *s == self.now).unwrap_or(0) as i32;
        self.now = all[(at + dir).rem_euclid(all.len() as i32) as usize];
    }

    /// The one in use is saved with this name.
    fn save_as(&mut self, name: &str) -> Result<(), &'static str> {
        if self.saved.iter().any(|(n, _)| n == name) {
            return Err("taken");
        }
        if self.saved.len() >= MOST {
            return Err("full");
        }
        self.saved.push((name.to_owned(), self.now));
        (self.draft, self.from) = (None, String::new());
        Ok(())
    }

    /// The changes in use go into the one they began from.
    fn update(&mut self) -> bool {
        let Some(i) = self.chosen().filter(|_| self.changed()) else { return false };
        self.saved[i].1 = self.now;
        (self.draft, self.from) = (None, String::new());
        true
    }

    fn rename(&mut self, name: &str) -> Result<(), &'static str> {
        let Some(i) = self.chosen() else { return Err("none") };
        if self.saved.iter().enumerate().any(|(o, (n, _))| o != i && n == name) {
            return Err("taken");
        }
        let was = std::mem::replace(&mut self.saved[i].0, name.to_owned());
        if self.from == was {
            self.from = name.to_owned();
        }
        Ok(())
    }

    /// The chosen one is no more, and the car is at its own balance.
    fn remove(&mut self) -> bool {
        let Some(i) = self.chosen() else { return false };
        self.saved.remove(i);
        (self.now, self.draft, self.from) = (OWN, None, String::new());
        true
    }
}

/// Whether a drivetrain is of a car the player does not drive, by the game's own word; false when that is not known.
pub(crate) fn another_car(drivetrain: u64) -> bool {
    let car = CAR.load(Relaxed);
    car != 0
        && HOOKED.load(Relaxed) == 1
        && ms() < ASKED_AT.load(Relaxed) + 1000
        && super::pointer_ok(drivetrain)
        && car_of(drivetrain).is_some_and(|c| c != car)
}

/// The step of the differentials in full (0x14026f7a0's call): it reads the engine's figures without looking whether
/// the car still has one, and the game stops with a car that has lost its engine. Such a car's differentials are
/// marked as not there, as the game marks those of an axle that is not driven.
unsafe extern "C" fn on_differentials(regs: *mut Regs) {
    static TOLD: AtomicBool = AtomicBool::new(false);
    // SAFETY: the game's own argument, a drivetrain and its step's state, each pointer checked.
    unsafe {
        let drivetrain = (*regs).rcx;
        if !pointer_ok(drivetrain) {
            return;
        }
        let state = raw::<u64>(drivetrain + 0x10);
        if !pointer_ok(state) || raw::<u64>(state + 0x2a0) != 0 {
            return;
        }
        for at in [0x10a2, 0x10d6, 0x110a] {
            ((state + at) as *mut u8).write(0);
        }
    }
    if !TOLD.swap(true, Relaxed) {
        tracing::info!("a car without an engine: its differentials are left out");
    }
}

/// Whether there is a car for the page to work on.
pub(crate) fn has_car() -> bool {
    OURS.load(Relaxed) && WHEELED.load(Relaxed)
}

/// The figures and the wheels driven as they are now. (The car's own layout asked for is its own.)
fn current() -> Setup {
    let wanted = drive::WANTED.load(Relaxed);
    Setup { v: std::array::from_fn(value), drive: if wanted == drive::OWN.load(Relaxed) { drive::STOCK } else { wanted }, drift: DRIFT.load(Relaxed), slide: slide() }
}

/// The player's model's, as `f` leaves it: on the car and in the file.
fn with_kept<T>(f: impl FnOnce(&mut Kept) -> T) -> Option<T> {
    let mut all = KEPT.lock().ok()?;
    let kept = all.entry(MODEL.load(Relaxed)).or_insert(NONE_KEPT);
    let answer = f(kept);
    let now = kept.now;
    if now != current() {
        put(now.v);
        drive::WANTED.store(now.drive, Relaxed);
        put_slide(now.slide);
        if DRIFT.swap(now.drift, Relaxed) != now.drift {
            KIT_WANTED.store(u8::from(now.drift), Relaxed);
        }
    }
    if let Some(f) = file("balances.ini") {
        // (whole or not at all: it holds what the user made)
        let tmp = f.with_extension("tmp");
        if std::fs::write(&tmp, written(&all)).is_ok() {
            let _ = std::fs::rename(&tmp, &f);
        }
    }
    Some(answer)
}

/// The menu's own choice of the wheels driven is part of the balance.
pub(crate) fn keep_drive() {
    if OURS.load(Relaxed) {
        with_kept(|k| k.edit(current()));
    }
}

/// The model now, for a name being typed; a name for a new one; the chosen one's name.
pub(crate) fn model() -> u64 {
    if has_car() { MODEL.load(Relaxed) } else { 0 }
}

pub(crate) fn new_name(word: &str) -> String {
    let all = KEPT.lock();
    let saved = all.as_ref().ok().and_then(|a| a.get(&MODEL.load(Relaxed))).map_or(&[][..], |k| &k.saved[..]);
    (1..).map(|n| format!("{word} {n}")).find(|name| !saved.iter().any(|(s, _)| s == name)).unwrap_or_default()
}

pub(crate) fn chosen_name() -> Option<String> {
    KEPT.lock().ok()?.get(&MODEL.load(Relaxed)).and_then(|k| k.chosen().map(|i| k.saved[i].0.clone()))
}

/// The balance in use saved with a name, or (`again`) the chosen one's name changed. What was wrong, in a word.
pub(crate) fn name(name: &str, again: bool) -> Result<(), &'static str> {
    if !has_car() {
        return Err("nocar");
    }
    let done = with_kept(|k| {
        if again {
            return k.rename(name);
        }
        // (the drift setup bought in a garage is part of what is saved)
        k.now.drift |= KIT_ON.load(Relaxed) == 1;
        k.save_as(name)
    }).unwrap_or(Err("nocar"));
    tracing::info!(again, ok = done.is_ok(), "balance: named (menu)");
    done
}

/// The changes put into the chosen one; and the chosen one taken away. Whether it was done.
pub(crate) fn update() -> bool {
    has_car() && with_kept(Kept::update).unwrap_or(false)
}

pub(crate) fn remove() -> bool {
    has_car() && with_kept(Kept::remove).unwrap_or(false)
}

fn file(name: &str) -> Option<std::path::PathBuf> {
    Some(std::path::PathBuf::from(std::env::var_os("LOCALAPPDATA")?).join("ManualVI").join(name))
}

// ---- The game's drift setup -----------------------------------------------------------------------------
/// The wheel kit the garages sell as "Drift Setup" (94983855) becomes nine parts, one a slot. Four of them are the
/// look of the tyres ([`LOOKS`]): those are left as the car has them, and the other five are put on one by one.
const PARTS: usize = 9;
/// Each slot, the kit's part for it, and the plain one (the same for every car that has the slot). The first is
/// the handling, which no other choice in a garage changes but another wheel kit.
const KIT_PARTS: [(u32, u32, u32); PARTS] = [
    (0xfb1f_80ff, 0xb8de_9df3, 0x95eb_379f), // handling
    (0xe6de_018f, 0x31c2_05c7, 0xe46b_eb24), // suspension
    (0x2210_2152, 0x9b50_ce8f, 0xa16c_dac3), // camber
    (0x2709_d15c, 0x3356_e64f, 0x1c80_385e), // spacing
    (0x85be_39be, 0x2de5_c4d0, 0xe00a_a295), // tyres
    (0x4066_5bb5, 0x7591_a50c, 0xa623_1a8b), // their grip
    (0x1793_7b6a, 0x0034_35b7, 0xc0a5_2072), // wall
    (0x892f_1b11, 0xfae7_4955, 0xd9d3_4d60), // tread
    (0x1e26_2ed5, 0x958c_04c1, 0x3691_749e), // the wall's lettering
];
/// The slots that make the kind of tyre: the tyre, its wall, its tread, its lettering.
const LOOKS: [usize; 4] = [4, 6, 7, 8];
/// The balance in use has it.
static DRIFT: AtomicBool = AtomicBool::new(false);
/// Whether the car has it: 0 no, 1 yes, 2 not known yet, 3 the car cannot.
static KIT_ON: AtomicU8 = AtomicU8::new(2);
/// What was asked for: 0 off, 1 on, 2 nothing.
static KIT_WANTED: AtomicU8 = AtomicU8::new(2);
/// Since when a change is on its way (the game takes a moment to put parts on; 0: none), and to what.
static KIT_SINCE: AtomicU64 = AtomicU64::new(0);
static KIT_TO: AtomicU8 = AtomicU8::new(2);
/// When the car became the player's.
static CAR_AT: AtomicU64 = AtomicU64::new(0);
const KIT_PATIENCE: u64 = 10_000;

/// The menu's switch.
pub(crate) fn turn_kit() {
    if !has_car() || KIT_ON.load(Relaxed) > 1 {
        return;
    }
    let wanted = KIT_WANTED.load(Relaxed);
    let on = if wanted < 2 { wanted == 0 } else { KIT_ON.load(Relaxed) == 0 };
    with_kept(|k| k.edit(Setup { drift: on, ..current() }));
    // (also when only the car had it, not the balance)
    KIT_WANTED.store(u8::from(on), Relaxed);
}

/// Whether the car has the kit: its handling is the kit's. (Many cars have nothing in some of the slots, and the
/// game's own kits go on them all the same.)
fn has_kit(has: &[u32; PARTS]) -> bool {
    has[0] == KIT_PARTS[0].1
}

/// What puts the setup on a car: the kit's parts it does not have yet, but for the tyres' look.
fn fit(has: &[u32; PARTS]) -> Vec<(bool, u32)> {
    (0..PARTS).filter(|i| !LOOKS.contains(i) && has[*i] != KIT_PARTS[*i].1).map(|i| (true, KIT_PARTS[i].1)).collect()
}

/// What takes the kit off a car: for each slot that still has the kit's part, what it had before put back, or
/// (nothing there before) the kit's part removed: (put on, part). Tyres the car had before stay, the kit's too.
fn undo(has: &[u32; PARTS], before: Option<[u32; PARTS]>) -> Vec<(bool, u32)> {
    let back = |i: usize| {
        let (_, kit, plain) = KIT_PARTS[i];
        match before.map(|b| b[i]) {
            Some(0) => (false, kit),
            Some(p) if p != kit && p != u32::MAX => (true, p),
            _ => (true, plain),
        }
    };
    let own = |i: usize| LOOKS.contains(&i) && before.is_some_and(|b| b[i] == KIT_PARTS[i].1);
    (0..PARTS).filter(|&i| has[i] == KIT_PARTS[i].1 && !own(i)).map(back).collect()
}

/// On a script's turn: puts the kit on or takes it off as asked, one change at a time.
fn step_kit(vehicle: [u64; 2], now: u64) {
    use super::susp::{ADD, IN_SLOT, REMOVE, VEHICLE_KIT};
    let b = base();
    // (in a garage the parts on the car are the garage's to try)
    if now < CAR_AT.load(Relaxed) + 1500 || !has_car() || super::shop::menu_up() || [IN_SLOT, VEHICLE_KIT, u64::from(ADD), u64::from(REMOVE)].iter().any(|n| !super::susp::native_ok(b + n)) {
        return;
    }
    let has: [u32; PARTS] = std::array::from_fn(|i| super::shop::call_with(b + IN_SLOT, &mut [vehicle[0], vehicle[1], u64::from(KIT_PARTS[i].0), 0])[0] as u32);
    if has.contains(&u32::MAX) {
        return;
    }
    // Not for what has no parts of its own (the game's adding would read past a missing record), nor two wheels.
    let parted = has.iter().any(|p| *p != 0) || ![0, u32::MAX].contains(&(super::shop::call_with(b + VEHICLE_KIT, &mut [vehicle[0], vehicle[1], 0, 0])[0] as u32));
    if !parted || !WHEELED.load(Relaxed) {
        if now > CAR_AT.load(Relaxed) + 5000 && KIT_ON.swap(3, Relaxed) != 3 {
            tracing::info!(parted, wheeled = WHEELED.load(Relaxed), "balance: the game's drift setup is not for this one");
        }
        return;
    }
    let on = u8::from(has_kit(&has));
    let before = || KEPT.lock().ok().and_then(|a| a.get(&MODEL.load(Relaxed)).and_then(|k| k.parts));
    let since = KIT_SINCE.load(Relaxed);
    if since != 0 {
        let to = KIT_TO.load(Relaxed);
        let done = on == to && if to == 1 { fit(&has).is_empty() } else { undo(&has, before()).is_empty() };
        if !done && now < since + KIT_PATIENCE {
            return;
        }
        KIT_SINCE.store(0, Relaxed);
        if KIT_WANTED.load(Relaxed) == to {
            KIT_WANTED.store(2, Relaxed);
        }
        tracing::info!(on, to, done, ms = now - since, has = ?has.map(|k| format!("{k:08x}")), "balance: the game's drift setup");
    } else if KIT_ON.load(Relaxed) == 1 && on == 0 && DRIFT.load(Relaxed) && KIT_WANTED.load(Relaxed) == 2 {
        // Another wheel kit was bought in a garage: that one stays.
        with_kept(|k| k.edit(Setup { drift: false, ..current() }));
        KIT_WANTED.store(2, Relaxed);
    }
    if KIT_ON.swap(on, Relaxed) > 1 {
        tracing::info!(on, has = ?has.map(|k| format!("{k:08x}")), "balance: the car's parts where the drift setup goes");
    }
    let wanted = KIT_WANTED.load(Relaxed);
    if wanted > 1 {
        return;
    }
    if on == wanted {
        KIT_WANTED.store(2, Relaxed);
        return;
    }
    let keys = if wanted == 1 {
        with_kept(|k| k.parts = Some(has));
        fit(&has)
    } else {
        undo(&has, before())
    };
    tracing::info!(wanted, has = ?has.map(|k| format!("{k:08x}")), put = ?keys.iter().map(|(on, k)| format!("{}{k:08x}", if *on { '+' } else { '-' })).collect::<Vec<_>>(), "balance: the game's drift setup asked");
    for (on, key) in keys {
        super::shop::call_with(b + u64::from(if on { ADD } else { REMOVE }), &mut [vehicle[0], vehicle[1], u64::from(key), 0]);
    }
    KIT_TO.store(wanted, Relaxed);
    KIT_SINCE.store(now, Relaxed);
}

/// A line for each balance: `<model's name hash, hex>:<now, saved or draft>:<wheels driven>:cg=35,fore=0,...:<name>`
/// (a draft's name is the one it began from), with `drift=1` for the drift setup and
/// `slide=0` or `1` for the backward slide's helpers; and `parts`, what it took the
/// place of.
fn written(all: &BTreeMap<u64, Kept>) -> String {
    let mut text = String::new();
    for (model, k) in all {
        let mut line = |what: &str, s: &Setup, name: &str| {
            let mut v = NAMES.iter().zip(s.v).map(|(n, v)| format!("{n}={v}")).collect::<Vec<_>>().join(",");
            v.push_str(if s.drift { ",drift=1" } else { "" });
            v.push_str(match s.slide { Some(true) => ",slide=1", Some(false) => ",slide=0", None => "" });
            let _ = write!(text, "{model:016x}:{what}:{}:{v}:{name}\r\n", s.drive);
        };
        if k.now != OWN {
            line("now", &k.now, "");
        }
        k.saved.iter().for_each(|(name, s)| line("saved", s, name));
        if let Some(s) = &k.draft {
            line("draft", s, &k.from);
        }
        if let Some(p) = &k.parts {
            let _ = write!(text, "{model:016x}:parts:0:{}:\r\n", p.map(|p| format!("{p:08x}")).join(","));
        }
    }
    text
}

fn read(text: &str) -> BTreeMap<u64, Kept> {
    let mut all = BTreeMap::new();
    for l in text.trim_start_matches('\u{feff}').lines() {
        let parts: Vec<&str> = l.trim().splitn(5, ':').collect();
        let [model, what, driven, v, name] = parts[..] else { continue };
        let Ok(model) = u64::from_str_radix(model, 16) else { continue };
        let drive = driven.parse().ok().filter(|d| [drive::STOCK, drive::REAR, drive::FRONT, drive::ALL].contains(d)).unwrap_or(drive::STOCK);
        let has = |f: &str| v.split(',').any(|x| x == f);
        let slide = if has("slide=0") { Some(false) } else { has("slide=1").then_some(true) };
        let setup = Setup { v: parse(&v.replace(',', "\n")), drive, drift: has("drift=1"), slide };
        let kept = all.entry(model).or_insert(NONE_KEPT);
        match what {
            "now" => kept.now = setup,
            "saved" if !name.is_empty() => kept.saved.push((name.to_owned(), setup)),
            "parts" => kept.parts = v.split(',').map(|p| u32::from_str_radix(p, 16).ok()).collect::<Option<Vec<_>>>().and_then(|p| p.try_into().ok()),
            "draft" => (kept.draft, kept.from) = (Some(setup), name.to_owned()),
            _ => {}
        }
    }
    all
}

/// The table from its file.
fn load() {
    let all = file("balances.ini").and_then(|f| std::fs::read_to_string(f).ok()).map(|t| read(&t)).unwrap_or_default();
    if let Ok(mut k) = KEPT.lock() {
        *k = all;
    }
}

/// The figures in the file's text; the car's own for any that is not there.
fn parse(text: &str) -> [i32; COUNT] {
    let mut all = STOCK;
    for (name, v) in text.lines().filter_map(|l| l.split_once('=')) {
        if let (Some(i), Ok(v)) = (NAMES.iter().position(|n| *n == name.trim()), v.trim().parse::<i32>()) {
            all[i] = v.clamp(RANGE[i].0, RANGE[i].1);
        }
    }
    all
}

fn put(v: [i32; COUNT]) {
    for (to, v) in VALUES.iter().zip(v) {
        to.store(v, Relaxed);
    }
}

pub(crate) fn install() {
    let b = base();
    if b == 0 || HOOKED.load(Relaxed) != 0 {
        return;
    }
    let known = peek::<[u8; 6]>(b + ENTITY_OF) == Some(ENTITY_OF_HEAD)
        && peek::<[u8; 8]>(b + GIVE) == Some(GIVE_HEAD)
        && [super::susp::LAST_VEHICLE, ENTITY_MODEL].iter().all(|n| super::susp::native_ok(b + n));
    if !known {
        HOOKED.store(2, Relaxed);
        tracing::warn!("balance: off (the game's code is not the one known)");
        return;
    }
    load();
    put(STOCK);
    // SAFETY: each function's first whole instructions, checked by the hook, entered only by its callers.
    let done = unsafe {
        super::hook::hook_entry((b + LEAN) as usize, &LEAN_HEAD, on_lean)
            .and_then(|()| super::hook::hook_entry((b + AXLES) as usize, &AXLES_HEAD, on_axles))
            .and_then(|()| super::hook::hook_entry((b + DAMPER) as usize, &DAMPER_HEAD, on_damper))
            .and_then(|()| super::hook::hook_entry((b + ROLL_BAR) as usize, &ROLL_BAR_HEAD, on_roll_bar))
            .and_then(|()| super::hook::hook_entry((b + SPRING) as usize, &SPRING_HEAD, on_spring))
            .and_then(|()| super::hook::redirect_call((b + GRIP_CALL) as usize, (b + GRIP_CALLED) as usize, on_grip))
            .and_then(|()| super::hook::redirect_call((b + SPUN_CALL) as usize, (b + SPUN_CALLED) as usize, on_spun))
            .and_then(|()| super::hook::redirect_jump((b + SOLVED_CALL) as usize, (b + SOLVED) as usize, on_solved))
            .and_then(|()| super::hook::replace_call((b + HELP_CALL) as usize, (b + HELP) as usize, on_help as *const () as usize))
            .and_then(|()| super::hook::replace_call((b + PLACE_CALL) as usize, (b + PLACE) as usize, on_place as *const () as usize))
    };
    // SAFETY: as above.
    if let Err(e) = unsafe { super::hook::redirect_call((b + DIFFS_CALL) as usize, (b + DIFFS) as usize, on_differentials) } {
        tracing::warn!("cars without an engine: not looked after: {e:#}");
    }
    HOOKED.store(if done.is_ok() { 1 } else { 2 }, Relaxed);
    match done {
        Ok(()) => tracing::info!(models = KEPT.lock().map_or(0, |k| k.len()), "balance: ready"),
        Err(e) => tracing::warn!("balance: off: {e:#}"),
    }
}

/// Which car the player drives, and its model's figures: asked of the game on a script's turn.
pub(crate) fn asked() {
    let now = ms();
    if HOOKED.load(Relaxed) != 1 || now < ASKED_AT.load(Relaxed) + 250 {
        return;
    }
    ASKED_AT.store(now, Relaxed);
    let b = base();
    let vehicle = super::shop::call_with(b + super::susp::LAST_VEHICLE, &mut [0; 2]);
    let words = [vehicle[0], vehicle[1]];
    let car = if words[0] == 0 {
        0
    } else {
        // SAFETY: the game's own lookup of an entity by its two words (first bytes checked in `install`).
        unsafe {
            let of: extern "C" fn(*const u64) -> u64 = std::mem::transmute((b + ENTITY_OF) as usize);
            of(words.as_ptr())
        }
    };
    let model = if car == 0 { 0 } else { super::shop::call_with(b + ENTITY_MODEL, &mut [words[0], words[1]])[0] };
    if CAR.load(Relaxed) == car && MODEL.load(Relaxed) == model {
        if car != 0 {
            step_kit(words, now);
        }
        return;
    }
    // (nothing acts on a car while its figures are being changed)
    OURS.store(false, Relaxed);
    WHEELED.store(false, Relaxed);
    WHEELS.iter().for_each(|w| w.store(0, Relaxed));
    LIFTS.iter().for_each(|l| l.store(UNSEEN, Relaxed));
    let kept = KEPT.lock().ok().and_then(|k| k.get(&model).map(|k| k.now));
    put(kept.map_or(STOCK, |k| k.v));
    let drift = kept.is_some_and(|k| k.drift);
    DRIFT.store(drift, Relaxed);
    put_slide(kept.and_then(|k| k.slide));
    KIT_ON.store(2, Relaxed);
    KIT_WANTED.store(if drift { 1 } else { 2 }, Relaxed);
    KIT_SINCE.store(0, Relaxed);
    CAR_AT.store(now, Relaxed);
    if car != 0 && MODEL.load(Relaxed) != model {
        drive::WANTED.store(kept.map_or(drive::STOCK, |k| k.drive), Relaxed);
    }
    SEEN_AT.store(0, Relaxed);
    if MODEL.swap(model, Relaxed) != model {
        BEST.store(0, Relaxed);
    }
    CAR.store(car, Relaxed);
    OURS.store(car != 0 && model != 0, Relaxed);
    tracing::info!(car = format_args!("{car:x}"), model = format_args!("{model:x}"), kept = kept.is_some(), "balance: the player's car");
}

/// One step of a figure from the page (its place in [`NAMES`]), or (past them) from one setup to the next.
pub(crate) fn change(row: usize, dir: i32, wrap: bool) {
    if !has_car() {
        return;
    }
    if row < COUNT {
        let ((low, high), next) = (RANGE[row], value(row) + STEP[row] * dir);
        VALUES[row].store(if wrap && next > high { low } else { next.clamp(low, high) }, Relaxed);
        with_kept(|k| k.edit(current()));
    } else {
        with_kept(|k| k.turn(dir));
        BEST.store(0, Relaxed);
    }
    tracing::info!(values = ?(0..COUNT).map(value).collect::<Vec<_>>(), "balance: set (menu)");
}

/// For the display.
pub(crate) fn state() -> String {
    let mut text = String::new();
    for (i, name) in NAMES.iter().enumerate() {
        let _ = write!(text, "bal{name}={}\r\n", value(i));
    }
    let side = f32::from_bits(PUSH[0].load(Relaxed)).abs();
    // The one in use: 0 the car's own, 1 a saved one, 2 changes not saved; the chosen one's name and how many there are.
    let (kind, chosen, count) = KEPT.lock().ok().and_then(|all| all.get(&MODEL.load(Relaxed)).map(|k| (if k.now == OWN { 0 } else { 1 + u8::from(k.changed()) }, k.chosen().map(|i| k.saved[i].0.clone()), k.saved.len()))).unwrap_or_default();
    let on = acts() && HOOKED.load(Relaxed) == 1;
    let _ = write!(
        text,
        "balkit={}\r\nbalkitcan={}\r\nbalkitbusy={}\r\nbalsetup={kind}\r\nbalchosen={}\r\nbalcount={count}\r\nbalcar={}\r\nbalnow={}\r\nbalbest={}\r\nbalg={}\r\n",
        if KIT_WANTED.load(Relaxed) < 2 { KIT_WANTED.load(Relaxed) } else { u8::from(KIT_ON.load(Relaxed) == 1) },
        u8::from(KIT_ON.load(Relaxed) != 3),
        u8::from(KIT_SINCE.load(Relaxed) != 0),
        chosen.unwrap_or_default(),
        u8::from(on),
        LEANS.load(Relaxed),
        BEST.load(Relaxed) / 100,
        if on { (side.min(9.9) * 10.0).round() as i32 } else { 0 }
    );
    text
}

/// On every drivetrain update; it notes the player's car alone.
pub(crate) fn step(drivetrain: u64) {
    if HOOKED.load(Relaxed) != 1 || !OURS.load(Relaxed) {
        return;
    }
    let Some(car) = car_of(drivetrain).filter(|c| *c == CAR.load(Relaxed)) else { return };
    let Some(holder) = peek::<u64>(drivetrain + 8).filter(|h| pointer_ok(*h)) else { return };
    let count = peek::<i32>(holder + 0x64).unwrap_or(0).clamp(0, 8) as usize;
    if count < 3 {
        return;
    }
    WHEELED.store(true, Relaxed);
    for (i, w) in WHEELS.iter().enumerate() {
        w.store(if i < count { peek::<u64>(holder + 0x2e8 + 8 * i as u64).unwrap_or(0) } else { 0 }, Relaxed);
    }
    let now = ms();
    SEEN_AT.store(now, Relaxed);
    watch(drivetrain, car, count, now);
}

/// Measures the lean and the time on two side wheels, and keeps lines of it for the log.
fn watch(drivetrain: u64, car: u64, count: usize, now: u64) {
    let (Some(right), Some(up)) = (peek::<f32>(car + 0x48), peek::<f32>(car + 0x68)) else { return };
    let lean = right.atan2(up).to_degrees();
    LEANS.store(lean.abs().round() as i32, Relaxed);
    let Some(data) = peek::<u64>(drivetrain + 0x10).filter(|p| pointer_ok(*p)) else { return };
    let down = peek::<[u8; 8]>(data + 0x1428).unwrap_or_default();
    // (the wheels' flag 2: the car's one side)
    let side = |i: usize| peek::<u8>(WHEELS[i].load(Relaxed) + 0x1198).unwrap_or(0) >> 1 & 1;
    let (mut on, mut sides) = (0, 0u8);
    for i in (0..count).filter(|i| down[*i] == 1) {
        on += 1;
        sides |= 1 << side(i);
    }
    let two = on >= 2 && sides != 3 && (12.0..80.0).contains(&lean.abs()) && super::body_speed(drivetrain).is_some_and(|v| v > 8.0);
    if two {
        let since = ON_TWO.load(Relaxed);
        if since == 0 {
            ON_TWO.store(now, Relaxed);
        } else {
            BEST.fetch_max((now - since) as u32, Relaxed);
        }
    } else {
        ON_TWO.store(0, Relaxed);
    }
    let [side_g, up_g] = [0, 1].map(|i| f32::from_bits(PUSH[i].load(Relaxed)));
    if !*LOG || current() == OWN || lean.abs() < 5.0 && on == count && side_g.abs() < 0.4 || now < LOGGED_AT.load(Relaxed) + 50 {
        return;
    }
    LOGGED_AT.store(now, Relaxed);
    if let Ok(mut l) = LINES.lock() {
        let angles: Vec<i32> = (0..count).map(|i| peek::<f32>(WHEELS[i].load(Relaxed) + 0xbd0).unwrap_or(0.0).to_degrees() as i32).collect();
        // Each wheel's speed, by its group.
        let speeds: Vec<i32> = (0..count as u64)
            .map(|i| peek::<u32>(data + 0x1320 + 4 * i).unwrap_or(0).min(21))
            .map(|g| peek::<f32>(data + 0x6e4 + 0x70 * u64::from(g)).unwrap_or(0.0) as i32)
            .collect();
        let lifts: Vec<f32> = LIFTS[..count].iter().map(|l| f32::from_bits(l.load(Relaxed))).collect();
        // The game's own marks of locked differentials (front, rear, between).
        let own = [0x10a0, 0x10d4, 0x1108].map(|at| peek::<u8>(data + at).unwrap_or(9));
        let _ = writeln!(
            l,
            "{now} lean={lean:.1} kmh={:.0} side_g={side_g:.2} up_g={up_g:.2} down={:?} two={} angles={angles:?} speeds={speeds:?} own={own:?} roll={:.2} added={:.2} caught={:.2} arm={lifts:.2?} car={:x} body={} rolling={:.3} given={:.3} other={:.3} held={} moved={} set={:?}",
            super::body_speed(drivetrain).unwrap_or(-1.0),
            &down[..count],
            u8::from(two),
            f32::from_bits(ROLLS[0].load(Relaxed)),
            f32::from_bits(ROLLS[1].load(Relaxed)),
            f32::from_bits(CAUGHT.load(Relaxed)),
            MODEL.load(Relaxed),
            u8::from(TO_BODY.load(Relaxed)),
            f32::from_bits(ROLLING.load(Relaxed)),
            f32::from_bits(GIVEN[0].swap(0, Relaxed)),
            f32::from_bits(GIVEN[1].swap(0, Relaxed)),
            HELD.swap(0, Relaxed),
            SOLVES.swap(0, Relaxed),
            (0..COUNT).map(value).collect::<Vec<_>>()
        );
    }
}

/// Writes the lines kept (the menu's thread).
pub(crate) fn flush() {
    static AT: AtomicU64 = AtomicU64::new(0);
    let now = ms();
    if now < AT.load(Relaxed) + 1000 {
        return;
    }
    AT.store(now, Relaxed);
    let Some(text) = LINES.lock().ok().map(|mut l| std::mem::take(&mut *l)).filter(|t| !t.is_empty()) else { return };
    use std::io::Write as _;
    if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(crate::root().join("logs").join("carsvimod-balance.txt")) {
        let _ = f.write_all(text.as_bytes());
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const TWO_WHEELS: [i32; COUNT] = [35, 0, 0, 80, 110, 110, 130, 130, 130, 130, 120, 120, 100, 100, 0, 1, 1, 0, 100];

    #[test]
    fn figures_are_read_and_kept_in_range() {
        let text: String = NAMES.iter().zip(TWO_WHEELS).map(|(n, v)| format!("{n}={v}\r\n")).collect();
        assert_eq!(parse(&text), TWO_WHEELS);
        assert_eq!(parse("15 70 130 50"), STOCK);
        let odd = parse("cg=999\nlean=-5\nnothing=3\ndiffr=1\nside=x");
        assert_eq!((odd[CG], odd[LEANING], odd[DIFF + 1], odd[SIDE]), (RANGE[CG].1, 0, 1, 0));
        assert!((0..COUNT).all(|i| [STOCK, TWO_WHEELS].iter().all(|v| (RANGE[i].0..=RANGE[i].1).contains(&v[i]))));
    }

    #[test]
    fn a_higher_weight_turns_the_car_over_in_a_corner() {
        // Turning left at 0.8 g: the ground pushes a 2000 kg car left (-x) and up. Up is z, ahead is y.
        let push = [-16_000.0, 0.0, 20_000.0];
        // Its weight 0.7 m up, the push all on the outer (right) wheels, 0.75 m out.
        let turn = |r: [f32; 3]| moved_turn([0.0; 3], push, [-r[0], -r[1], -r[2]]);
        let low = turn([0.75, 0.0, -0.7]);
        // A turn about +y takes up to the right: rolling over outwards. Low it falls back on its wheels, high it goes.
        assert!(low[1] < 0.0);
        let high = moved_turn(low, push, [0.0, 0.0, 0.35]);
        assert!(high[1] > 0.0);
        let same = turn([0.75, 0.0, -1.05]);
        assert!(high.iter().zip(same).all(|(a, b)| (a - b).abs() < 1.0));
    }

    #[test]
    fn catching_only_stands_the_car_up() {
        // Leaning 40 degrees to its right (right points down), held up by one weight, pushed along the road by `t`.
        let at = |low: f32, t: f32| {
            let (sin, cos) = 40f32.to_radians().sin_cos();
            // `t` tips it over; along the car: side = -low * (t cos + sin), up = cos - t sin.
            catching(-low * sin, cos, -low * (t * cos + sin), cos - t * sin, LIFTED)
        };
        let full = LIFTED * 40f32.to_radians().cos();
        for low in [1.0, -1.0] {
            // The game's own turn that tips it over has the sign of `low`.
            assert!((at(low, -0.5) + low * 0.5 * full).abs() < 1e-4);
            assert!(at(low, 0.0).abs() < 1e-4);
            assert!(at(low, 0.4).abs() < 1e-4);
        }
        assert_eq!(catching(-0.1, 0.99, 0.6, 1.0, LIFTED), 0.0);
        assert_eq!(catching(-0.1, -0.99, 0.6, 1.0, LIFTED), 0.0);
    }

    #[test]
    fn the_drift_setup_goes_on_and_off() {
        let (kit, plain) = (KIT_PARTS.map(|p| p.1), KIT_PARTS.map(|p| p.2));
        assert!(has_kit(&kit) && !has_kit(&plain) && !has_kit(&[0; PARTS]));
        // Off: every part back to what the car had; the plain one where that is not known or was the kit's own;
        // out where there was nothing.
        let mut before = plain;
        (before[1], before[3], before[8]) = (7, kit[3], 0);
        assert_eq!(undo(&kit, None), plain.map(|p| (true, p)));
        let back = undo(&kit, Some(before));
        assert_eq!([back[1], back[3], back[8], back[0]], [(true, 7), (true, plain[3]), (false, kit[8]), (true, plain[0])]);
        // On: all but the tyres' look, which stays, on and off again.
        let mut on = plain;
        let put = fit(&plain);
        assert_eq!(put, [0, 1, 2, 3, 5].map(|i| (true, kit[i])));
        [0, 1, 2, 3, 5].iter().for_each(|&i| on[i] = kit[i]);
        assert!(has_kit(&on) && fit(&on).is_empty() && LOOKS.iter().all(|&i| on[i] == plain[i]));
        assert_eq!(undo(&on, Some(plain)), [0, 1, 2, 3, 5].map(|i| (true, plain[i])));
        // Tyres that were the kit's own before stay too.
        assert_eq!(undo(&kit, Some(kit)).len(), 5);
        // What was changed since in a garage is left.
        let mut has = kit;
        has[4] = 9;
        assert!(undo(&has, None).len() == 8 && undo(&plain, None).is_empty());
    }

    #[test]
    fn every_model_keeps_its_own_balances() {
        let of = |cg, drive| {
            let mut v = STOCK;
            v[CG] = cg;
            Setup { v, drive, drift: drive == drive::ALL, slide: [None, Some(false), Some(true)][(cg / 10 % 3) as usize] }
        };
        let mut k = NONE_KEPT;
        // Nothing is there but the car's own.
        k.turn(1);
        assert_eq!((k.now, k.chosen(), k.changed()), (OWN, None, false));
        // Changes, saved with a name; the wheels driven are part of it.
        k.edit(of(10, drive::STOCK));
        k.edit(of(10, drive::REAR));
        assert!(k.changed() && k.draft == Some(of(10, drive::REAR)));
        assert_eq!(k.save_as("درفت: 1"), Ok(()));
        assert_eq!((k.changed(), k.chosen(), k.draft), (false, Some(0), None));
        assert_eq!(k.save_as("درفت: 1"), Err("taken"));
        // Changed from there: another one, or put back into it.
        k.edit(of(20, drive::REAR));
        assert_eq!((k.changed(), k.chosen(), &k.from[..]), (true, Some(0), "درفت: 1"));
        assert_eq!(k.save_as("two"), Ok(()));
        // Round them all, the unsaved changes too, whatever was on when they were left.
        k.edit(of(30, drive::ALL));
        let round: Vec<Setup> = (0..4).map(|_| { k.turn(1); k.now }).collect();
        assert_eq!(round, [OWN, of(10, drive::REAR), of(20, drive::REAR), of(30, drive::ALL)]);
        assert_eq!(k.chosen(), Some(1));
        k.parts = Some(KIT_PARTS.map(|p| p.2));
        let all = BTreeMap::from([(0xfa53_8e91_0000_0001, k.clone())]);
        assert_eq!(read(&written(&all)), all);
        assert_eq!(k.rename("درفت: 1"), Err("taken"));
        assert_eq!(k.rename("rain"), Ok(()));
        assert!(k.changed() && k.update() && !k.update());
        assert_eq!(k.saved[1], ("rain".to_owned(), of(30, drive::ALL)));
        // Back to the car's own, nothing is chosen; a change from it belongs to none.
        k.turn(1);
        assert!(k.chosen().is_none() && !k.remove() && k.rename("x") == Err("none"));
        k.edit(of(40, drive::STOCK));
        assert_eq!((k.chosen(), k.update()), (None, false));
        k.turn(-1);
        assert!(k.remove() && k.now == OWN && k.saved.len() == 1);
        assert_eq!(written(&BTreeMap::from([(7, NONE_KEPT)])), "");
        assert!(read("junk\nzz:now:0:cg=1:\n7:cg=1;;0\n").is_empty());
    }

    #[test]
    fn springs_keep_the_height() {
        assert_eq!(pressed(0.1, 0.1, 200), 0.1);
        assert!((pressed(0.15, 0.1, 200) - 0.2).abs() < 1e-6);
        assert_eq!(pressed(0.0, 0.1, 200), 0.0);
        assert_eq!(pressed(0.02, 0.1, 50), 0.02);
        assert!((pressed(0.2, 0.1, 50) - 0.15).abs() < 1e-6);
    }

    #[test]
    fn a_car_without_an_engine_has_no_differentials() {
        for (engine, left) in [(0u64, 0u8), (0x10_0000, 1)] {
            let mut state = vec![0u64; 0x230];
            let at = state.as_mut_ptr() as u64;
            // SAFETY: inside the block above.
            unsafe {
                ((at + 0x2a0) as *mut u64).write(engine);
                for flag in [0x10a2, 0x10d6, 0x110a] {
                    ((at + flag) as *mut u8).write(1);
                }
                let drivetrain = [0u64, 0, at];
                let mut regs = Regs { rax: 0, rcx: drivetrain.as_ptr() as u64, rdx: 0, r8: 0, r9: 0, r10: 0, r11: 0, flags: 0, ret: 0 };
                on_differentials(&mut regs);
                assert_eq!([0x10a2, 0x10d6, 0x110a].map(|f| ((at + f) as *const u8).read()), [left; 3]);
            }
        }
    }

    #[test]
    fn locked_differentials_keep_what_is_carried() {
        let of = |speeds: [f32; 4]| std::array::from_fn::<_, 4, _>(|i| Turning { end: end_of(i), inertia: if i < 2 { 1.0 } else { 2.0 }, speed: speeds[i] });
        let carried = |p: &[Turning]| p.iter().map(|p| p.inertia * p.speed).sum::<f32>();
        let start = of([10.0, 14.0, 0.0, 40.0]);
        let mut rear = start;
        locked(&mut rear, false, true, false);
        assert_eq!(rear, of([10.0, 14.0, 20.0, 20.0]));
        let mut between = start;
        locked(&mut between, false, false, true);
        assert!((carried(&between) - carried(&start)).abs() < 1e-3);
        assert!((between[0].speed + between[1].speed - between[2].speed - between[3].speed).abs() < 1e-3);
        assert!((between[3].speed - between[2].speed - 40.0).abs() < 1e-3);
        let mut all = start;
        locked(&mut all, true, true, true);
        assert!(all.iter().all(|p| (p.speed - all[0].speed).abs() < 1e-4) && (carried(&all) - carried(&start)).abs() < 1e-3);
        let mut open = start;
        locked(&mut open, false, false, false);
        assert_eq!(open, start);
    }

    #[test]
    fn a_leaning_tyre_keeps_grip() {
        let grip = |a: f32| 1.0 - 3.2 * (1.0 - a.cos());
        let a = 45f32.to_radians();
        assert_eq!(eased(a, 0), a);
        assert_eq!(eased(a, 100), 0.0);
        assert!(grip(a) < 0.1 && grip(eased(a, 70)) > 0.9);
    }
}
