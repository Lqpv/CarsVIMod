//! Tyre size: how much bigger or smaller the tyres of the player's car are than its own, front and rear, set
//! from a row of the garage's Wheels tab ("Tire Size": `susp.rs` offers it and keeps the figures). The rims
//! stay as they are: only the rubber round them grows or shrinks.
//!
//! A wheel holds its tyre's radius and its rim's twice: as the kit on the car has them ([`OWN`]) and as they
//! are now ([`NOW`], smaller than the kit's once a tyre is flat). The game writes both when a part is put on
//! and leaves them be otherwise. So the tyre's radius is written in both places and the wheel is marked as
//! resized ([`RESIZED`], as the game's own setter marks it). Two things do not follow by themselves:
//!
//! * The ground is felt with the round shape of the wheel in the car's model, whatever the radius says,
//!   unless the wheel has a shape of its own ([`SHAPE`]). It is given one: a copy of the model's with the
//!   tyre's radius. The game takes it off on every update of the car, before the ground is felt, so it is
//!   put back where that begins ([`on_feel`]); the copy counts so many users that the game never frees it.
//! * The drawn tyre is shaped from both radii (the rubber fills from the rim's to the tyre's) when its
//!   drawing is made. On a script's turn ([`show`]) the drawings of the car's wheels are told to take their
//!   sizes again, by the call the game makes when it makes them.
//!
//! What is added goes on top of the game's own radius, kept per wheel and taken again whenever the game
//! writes a new one (another tyre or wheel kit). A flat tyre, or a wheel without one, is left alone.

use super::{base, peek, pointer_ok};
use super::hook::Regs;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering::{Acquire, Relaxed, Release}};
use std::sync::Mutex;

/// In a wheel: the tyre's and the rim's radius as the kit has them, and as they are now (metres).
const OWN: u64 = 0x1284;
const NOW: u64 = 0x1290;
/// In a wheel: a byte whose bit 3 says its size changed.
const RESIZED: u64 = 0x1199;
/// The least rubber left round a rim, metres.
const LEAST: f32 = 0.025;
/// How fast a tyre is brought to its size, metres a second.
const RATE: f32 = 0.25;
/// How often the car's wheels are drawn anew while its tyres change, milliseconds.
const EVERY: u64 = 60;

/// In a wheel: the shape of its own the ground is felt with (0: the model's), its place among the model's
/// parts, and its entity.
const SHAPE: u64 = 0x980;
const PART: u64 = 0x11ae;
const ENTITY: u64 = 0x1160;
/// In a shape: its kind (byte), its radius, the box round it (half width, radius, radius), its users.
const KIND: usize = 0x10;
const RADIUS: usize = 0x14;
const BOX_MOST: usize = 0x20;
const BOX_LEAST: usize = 0x30;
const USERS: usize = 0x3c;
/// The kind of a wheel's shape, and the bytes of one.
const DISC: u8 = 8;
const SHAPE_SIZE: usize = 0x80;

/// An entity's wheels, and its body, both by its handle (`+0x9c`); the wheels placed again (wheels, 0).
/// With their first bytes.
const WHEELS_OF: u64 = 0x515_D910;
const BODY_OF: u64 = 0x4E2_5990;
const PLACE: u64 = 0x5E_D160;
const BY_HANDLE_HEAD: [u8; 12] = [0x89, 0xc8, 0x25, 0x00, 0x00, 0x3e, 0x00, 0x3d, 0x00, 0x00, 0x04, 0x00];
const BODY_HEAD: [u8; 14] = [0xb8, 0x11, 0x05, 0x00, 0x00, 0x48, 0x8d, 0x15, 0x14, 0x9a, 0xd9, 0x05, 0xc4, 0xe2];
const PLACE_HEAD: [u8; 6] = [0x83, 0x79, 0x64, 0x00, 0x0f, 0x8e];
/// The function that feels the ground under a wheel (wheel, ...), and its first bytes.
const FEEL: u64 = 0x10_5560;
const FEEL_HEAD: [u8; 8] = [0x41, 0x57, 0x41, 0x56, 0x41, 0x55, 0x41, 0x54];
/// The call of a wheel's drawing that takes its sizes from the wheels (drawing, drawn car, 1): its place in
/// the table of a drawing's calls, and what it is for a tyre and for a rim.
const TAKE_SIZES: u64 = 0x130;
const OF_A_TYRE: u64 = 0xAF_E9C0;
const OF_A_RIM: u64 = 0x27_5D10;

/// A wheel resized: the game's own radius of its tyre, and the one written.
#[derive(Clone, Copy)]
struct Tyre {
    wheel: u64,
    own: f32,
    set: f32,
}

/// A copy of a wheel's shape, as the game lays one out.
#[repr(C, align(16))]
struct Shape([u8; SHAPE_SIZE]);

/// The shapes given to wheels, by wheel. Kept for good: the game may still be feeling the ground with one.
static SHAPES: Mutex<Vec<(u64, u64)>> = Mutex::new(Vec::new());
/// The wheels that are to have a shape of ours, and those shapes: read where the ground is felt, on the
/// game's physics threads, so without a lock.
static GIVEN: [(AtomicU64, AtomicU64); 32] = [const { (AtomicU64::new(0), AtomicU64::new(0)) }; 32];
static HOOKED: AtomicBool = AtomicBool::new(false);
/// The wheels resized lately (a car left and come back to still has our sizes in its wheels).
static TYRES: Mutex<Vec<Tyre>> = Mutex::new(Vec::new());
static STEPPED: AtomicU64 = AtomicU64::new(0);
/// A wheel of the car resized since its look was last renewed (0 none), and when that was.
static STALE: AtomicU64 = AtomicU64::new(0);
static SHOWN_AT: AtomicU64 = AtomicU64::new(0);
static TOLD: AtomicBool = AtomicBool::new(false);

/// Gets ready to resize tyres. Returns whether that can be done: the game's code is the one known.
pub(crate) fn install() -> bool {
    if HOOKED.load(Relaxed) {
        return true;
    }
    if !known() {
        return false;
    }
    // SAFETY: the function's first whole instructions, checked by the hook, entered only by its callers.
    match unsafe { super::hook::hook_entry((base() + FEEL) as usize, &FEEL_HEAD, on_feel) } {
        Ok(()) => HOOKED.store(true, Relaxed),
        Err(e) => tracing::warn!("tyre size: not offered: {e:#}"),
    }
    HOOKED.load(Relaxed)
}

/// Before the ground is felt under a wheel: one with a resized tyre gets its shape back.
unsafe extern "C" fn on_feel(regs: *mut Regs) {
    // SAFETY: the trampoline's registers.
    let wheel = unsafe { (*regs).rcx };
    let Some((_, shape)) = GIVEN.iter().find(|(w, _)| wheel != 0 && w.load(Acquire) == wheel) else { return };
    let shape = shape.load(Acquire);
    // Only while the tyre has the shape's radius: not once it is flat, nor for another car's wheel made in
    // the same place.
    if shape != 0 && peek::<u64>(wheel + SHAPE) == Some(0) && peek::<f32>(wheel + NOW).is_some_and(|r| peek::<f32>(shape + RADIUS as u64) == Some(r)) {
        // SAFETY: the wheel's own empty field, on the thread about to read it.
        unsafe { ((wheel + SHAPE) as *mut u64).write_unaligned(shape) };
    }
}

/// Keeps for [`on_feel`] which shape a wheel is to have (0: none).
fn give(wheel: u64, shape: u64) {
    static NEXT: AtomicU64 = AtomicU64::new(0);
    let slot = GIVEN.iter().find(|(w, _)| w.load(Relaxed) == wheel);
    if shape == 0 {
        if let Some((w, _)) = slot {
            w.store(0, Release);
        }
        return;
    }
    let (w, s) = slot.or_else(|| GIVEN.iter().find(|(w, _)| w.load(Relaxed) == 0)).unwrap_or_else(|| &GIVEN[NEXT.fetch_add(1, Relaxed) as usize % GIVEN.len()]);
    if w.load(Relaxed) != wheel {
        w.store(0, Release);
    }
    s.store(shape, Release);
    w.store(wheel, Release);
}

fn known() -> bool {
    let b = base();
    b != 0
        && peek::<[u8; 12]>(b + WHEELS_OF) == Some(BY_HANDLE_HEAD)
        && peek::<[u8; 14]>(b + BODY_OF) == Some(BODY_HEAD)
        && peek::<[u8; 6]>(b + PLACE) == Some(PLACE_HEAD)
}

/// The radius to have: the game's own with what is added, but never less than the rim with some rubber on
/// it (nor changed at all, when nothing is added).
fn wanted(own: f32, rim: f32, add: f32) -> f32 {
    if add == 0.0 { own } else { (own + add).max((rim + LEAST).min(own)) }
}

/// The game's own radius: the one kept while the wheel still holds what was written, else what it holds.
fn own_of(kept: Option<&Tyre>, now: f32) -> f32 {
    match kept {
        Some(k) if (now - k.set).abs() <= 1e-5 => k.own,
        _ => now,
    }
}

fn toward(now: f32, want: f32, reach: f32) -> f32 {
    if (want - now).abs() <= reach { want } else { now + reach.copysign(want - now) }
}

/// The shape of a wheel in its car's model.
fn models_shape(wheel: u64) -> Option<[u8; SHAPE_SIZE]> {
    let at = |a: u64| peek::<u64>(a).filter(|p| pointer_ok(*p));
    let handle = peek::<u32>(at(wheel + ENTITY)? + 0x9c)?;
    // SAFETY: the game's own lookup (its first bytes checked when the row was offered): it only reads.
    let body = unsafe {
        let body_of: extern "C" fn(u32) -> u64 = std::mem::transmute((base() + BODY_OF) as usize);
        body_of(handle)
    };
    let model = at(at(Some(body).filter(|b| pointer_ok(*b))? + 0x18)? + 0x1a8)?;
    let part = u64::try_from(peek::<i16>(wheel + PART)?).ok()?;
    let first = peek::<u16>(at(model + 0x20)? + 0x1a + part * 0x70).filter(|i| *i != 0xffff)? as u64;
    let of_all = peek::<u16>(at(model + 0x28)? + 0x4a + first * 0x50).filter(|i| *i != 0xffff)? as u64;
    let shape = at(at(at(at(model + 0x10)? + 0x20)? + 0x70)? + 8 * of_all)?;
    let mut bytes = [0u8; SHAPE_SIZE];
    for (i, of) in bytes.chunks_exact_mut(16).enumerate() {
        of.copy_from_slice(&peek::<[u8; 16]>(shape + 16 * i as u64)?);
    }
    Some(bytes).filter(|s| s[KIND] == DISC && (0.05..3.0).contains(&float(s, RADIUS)))
}

fn float(shape: &[u8; SHAPE_SIZE], at: usize) -> f32 {
    f32::from_le_bytes([shape[at], shape[at + 1], shape[at + 2], shape[at + 3]])
}

/// The shape with another radius, and with too many users to be freed.
fn sized(mut shape: [u8; SHAPE_SIZE], radius: f32) -> [u8; SHAPE_SIZE] {
    let mut put = |at: usize, v: [u8; 4]| shape[at..at + 4].copy_from_slice(&v);
    put(RADIUS, radius.to_le_bytes());
    for i in [4, 8] {
        put(BOX_MOST + i, radius.to_le_bytes());
        put(BOX_LEAST + i, (-radius).to_le_bytes());
    }
    put(USERS, 0x4000_0000i32.to_le_bytes());
    shape
}

/// Lets a wheel feel the ground with this radius (`None`: with the model's shape again).
fn feel(wheel: u64, radius: Option<f32>) {
    let Ok(mut shapes) = SHAPES.lock() else { return };
    let Some(has) = peek::<u64>(wheel + SHAPE) else { return };
    let ours = shapes.iter().find(|(w, _)| *w == wheel).map(|(_, s)| *s);
    // One the game itself gave is left alone.
    if has != 0 && Some(has) != ours {
        return;
    }
    let put = match (radius, ours) {
        (None, _) => 0,
        (Some(r), Some(s)) => {
            if peek::<f32>(s + RADIUS as u64) != Some(r) || peek::<u32>(s + USERS as u64).is_none_or(|n| n < 0x2000_0000) {
                let Some(of_model) = models_shape(wheel) else { return };
                // SAFETY: a shape of ours, never freed.
                unsafe { (s as *mut [u8; SHAPE_SIZE]).write(sized(of_model, r)) };
            }
            s
        }
        (Some(r), None) => {
            let Some(of_model) = models_shape(wheel) else { return };
            let s = Box::leak(Box::new(Shape(sized(of_model, r)))) as *mut Shape as u64;
            shapes.push((wheel, s));
            s
        }
    };
    give(wheel, put);
    if has != put {
        // SAFETY: the wheel's own field, empty or holding ours (checked above).
        unsafe { ((wheel + SHAPE) as *mut u64).write_unaligned(put) };
    }
}

/// On the player's drivetrain update: the tyres' radii are brought to their own with these added (metres,
/// front and rear). Returns whether something was written (the car is then woken).
pub(crate) fn step(holder: u64, add: (f32, f32), now_ms: u64) -> bool {
    let Ok(mut tyres) = TYRES.lock() else { return false };
    // Nothing asked and nothing resized: the wheels are not looked at.
    if add == (0.0, 0.0) && tyres.is_empty() {
        return false;
    }
    let reach = RATE * now_ms.saturating_sub(STEPPED.swap(now_ms, Relaxed)).min(50) as f32 / 1000.0;
    let count = peek::<i32>(holder + 0x64).unwrap_or(0).clamp(0, 8) as u64;
    let mut written = false;
    for i in 0..count {
        let Some(wheel) = peek::<u64>(holder + 0x2e8 + 8 * i).filter(|w| pointer_ok(*w)) else { continue };
        let (Some([radius, rim]), Some(now), Some(ahead)) = (peek::<[f32; 2]>(wheel + OWN), peek::<f32>(wheel + NOW), peek::<f32>(wheel + 0x1204)) else { continue };
        if !(0.1..2.0).contains(&radius) || !(0.03..2.0).contains(&rim) || (now - radius).abs() > 1e-4 {
            continue;
        }
        let at = tyres.iter().position(|t| t.wheel == wheel);
        let own = own_of(at.map(|i| &tyres[i]), radius);
        let more = if ahead > 0.0 { add.0 } else { add.1 };
        let want = toward(radius, wanted(own, rim, more), reach);
        if (want - radius).abs() > 1e-6 {
            // SAFETY: the wheel's own figures, read just above (the car's data: the game writes them only
            // when a part is put on), on the vehicle's update.
            unsafe {
                ((wheel + OWN) as *mut f32).write_unaligned(want);
                ((wheel + NOW) as *mut f32).write_unaligned(want);
                let mark = (wheel + RESIZED) as *mut u8;
                mark.write(mark.read() | 8);
            }
            STALE.store(wheel, Relaxed);
            written = true;
        }
        if at.is_some() || more != 0.0 {
            feel(wheel, ((want - own).abs() > 1e-6).then_some(want));
        }
        match at {
            Some(i) => tyres[i] = Tyre { wheel, own, set: want },
            None if more != 0.0 => tyres.push(Tyre { wheel, own, set: want }),
            None => {}
        }
    }
    // A tyre back at its own size is no longer followed.
    if add == (0.0, 0.0) {
        tyres.retain(|t| (t.own - t.set).abs() > 1e-6);
    }
    while tyres.len() > 64 {
        tyres.remove(0);
    }
    written
}

/// On a script's turn: a car whose tyres were resized has its wheels placed again and drawn anew.
pub(crate) fn show(now_ms: u64) {
    if STALE.load(Relaxed) == 0 || now_ms < SHOWN_AT.load(Relaxed) + EVERY {
        return;
    }
    let wheel = STALE.swap(0, Relaxed);
    SHOWN_AT.store(now_ms, Relaxed);
    let Some(entity) = peek::<u64>(wheel + ENTITY).filter(|e| pointer_ok(*e)) else { return };
    let Some(handle) = peek::<u32>(entity + 0x9c) else { return };
    let b = base();
    // SAFETY: the game's own functions, their first bytes checked when the row was offered, called as the
    // game calls them after it sizes a wheel; what each returns is checked before it is used.
    unsafe {
        let wheels_of: extern "C" fn(u32) -> u64 = std::mem::transmute((b + WHEELS_OF) as usize);
        let place: extern "C" fn(u64, u64) = std::mem::transmute((b + PLACE) as usize);
        let wheels = wheels_of(handle);
        // The entity's own set of wheels, with this one in it.
        let list = peek::<u64>(wheels + 0x98).filter(|l| pointer_ok(wheels) && pointer_ok(*l));
        let count = peek::<i32>(wheels + 0x94).unwrap_or(0).clamp(0, 16) as u64;
        let ours = list.is_some_and(|l| (0..count).any(|i| peek::<u64>(l + 8 * i) == Some(wheel)));
        if !ours {
            return;
        }
        place(wheels, 0);
        let drawn = draw_again(entity);
        if !TOLD.swap(true, Relaxed) {
            tracing::info!(count, drawn, "tyre size: a car's tyres resized");
        }
    }
}

/// The drawings of a car's wheels take their sizes again. Returns how many did.
fn draw_again(entity: u64) -> usize {
    let at = |a: u64| peek::<u64>(a).filter(|p| pointer_ok(*p));
    let Some(car) = at(entity + 0x28).filter(|c| at(*c + 0x848) == Some(entity)) else { return 0 };
    let Some(groups) = at(car + 0x858) else { return 0 };
    let b = base();
    let mut told = 0;
    for i in 0..peek::<u32>(car + 0x854).unwrap_or(0).min(64) as u64 {
        let Some(group) = at(groups + 8 * i) else { continue };
        for j in 0..peek::<u32>(group + 0x14).unwrap_or(0).min(64) as u64 {
            let Some(drawing) = at(group + 0x18 + 8 * j) else { continue };
            let Some(call) = at(drawing).and_then(|calls| peek::<u64>(calls + TAKE_SIZES)) else { continue };
            if call != b + OF_A_TYRE && call != b + OF_A_RIM {
                continue;
            }
            // SAFETY: one of the two known calls, on a drawing of that kind in the car's own list, as the
            // game makes it when the drawing is made.
            unsafe {
                let take: extern "C" fn(u64, u64, u8) = std::mem::transmute(call as usize);
                take(drawing, car, 1);
            }
            told += 1;
        }
    }
    told
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_rubber_never_goes_under_the_rim() {
        assert!((wanted(0.40, 0.25, 0.10) - 0.50).abs() < 1e-6);
        assert!((wanted(0.40, 0.25, -0.10) - 0.30).abs() < 1e-6);
        assert!((wanted(0.40, 0.35, -0.10) - 0.375).abs() < 1e-6);
        // A tyre thinner than that of its own stays as it is.
        assert_eq!(wanted(0.36, 0.35, -0.10), 0.36);
        assert_eq!(wanted(0.36, 0.35, 0.0), 0.36);
    }

    #[test]
    fn the_games_own_size_is_kept_until_the_game_writes_another() {
        let kept = Tyre { wheel: 1, own: 0.40, set: 0.50 };
        assert_eq!(own_of(None, 0.40), 0.40);
        assert_eq!(own_of(Some(&kept), 0.50), 0.40);
        assert_eq!(own_of(Some(&kept), 0.45), 0.45);
    }

    #[test]
    fn a_shape_gets_the_radius_all_round() {
        let mut disc = [0u8; SHAPE_SIZE];
        disc[KIND] = DISC;
        disc[BOX_MOST..BOX_MOST + 4].copy_from_slice(&0.1f32.to_le_bytes());
        let s = sized(disc, 0.5);
        assert_eq!((float(&s, RADIUS), float(&s, BOX_MOST), s[KIND]), (0.5, 0.1, DISC));
        assert_eq!((float(&s, BOX_MOST + 4), float(&s, BOX_MOST + 8)), (0.5, 0.5));
        assert_eq!((float(&s, BOX_LEAST + 4), float(&s, BOX_LEAST + 8)), (-0.5, -0.5));
        assert_eq!(s[USERS..USERS + 4], 0x4000_0000i32.to_le_bytes());
    }

    #[test]
    fn a_wheel_is_kept_with_its_shape_and_let_go() {
        let shape_of = |wheel: u64| GIVEN.iter().find(|(w, _)| w.load(Relaxed) == wheel).map(|(_, s)| s.load(Relaxed));
        give(0x10, 0x100);
        give(0x20, 0x200);
        give(0x10, 0x110);
        assert_eq!((shape_of(0x10), shape_of(0x20)), (Some(0x110), Some(0x200)));
        give(0x10, 0);
        assert_eq!((shape_of(0x10), shape_of(0x20)), (None, Some(0x200)));
        // More wheels than there is room for: the newest are kept.
        for w in 1..=GIVEN.len() as u64 + 4 {
            give(0x1000 * w, w);
        }
        assert_eq!(shape_of(0x1000 * (GIVEN.len() as u64 + 4)), Some(GIVEN.len() as u64 + 4));
    }

    #[test]
    fn a_size_is_reached_a_step_at_a_time() {
        assert!((toward(0.40, 0.50, 0.01) - 0.41).abs() < 1e-6);
        assert!((toward(0.50, 0.40, 0.01) - 0.49).abs() < 1e-6);
        assert_eq!(toward(0.495, 0.50, 0.01), 0.50);
    }
}
