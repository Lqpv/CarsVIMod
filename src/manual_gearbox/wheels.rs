//! The player's car's driven wheels, for the slipping clutch.
//!
//! The drivetrain update of the player's car (the title's thread) gives the car's wheels (see drive.rs:
//! `[drivetrain + 8]` the car, `+0x64` the count, `+0x2e8` the wheels). Per wheel: `+0x14` its spin (rad/s),
//! `+0xa0` its ground contacts, `+0x1290` its radius (m), `+0xb94` the road's speed along it (m/s), driven
//! when bit 0x10 of `+0x1198` is set and its drive share (`[+0x1188] + 8`) is above 0.

use super::peek;

const CAR: u64 = 0x8;
const WHEEL_COUNT: u64 = 0x64;
const WHEELS: u64 = 0x2e8;
const SPIN: u64 = 0x14;
const CONTACTS: u64 = 0xa0;
const ROAD_ALONG: u64 = 0xb94;
const DRIVE_DATA: u64 = 0x1188;
const FLAGS: u64 = 0x1198;
const DRIVEN: u8 = 0x10;
const RADIUS: u64 = 0x1290;

/// The driven wheels on the ground: how fast they roll and how fast the road passes under them along their
/// heading (m/s, the mean of both; below zero backwards). None when no driven wheel touches or reads.
pub fn driven_speeds(drivetrain: u64) -> Option<(f32, f32)> {
    let car: u64 = peek(drivetrain + CAR)?;
    let count: i32 = peek(car + WHEEL_COUNT)?;
    if !(2..=10).contains(&count) {
        return None;
    }
    let (mut rolling, mut road, mut n) = (0.0f32, 0.0f32, 0u32);
    for i in 0..count as u64 {
        let wheel: u64 = peek(car + WHEELS + 8 * i)?;
        let flags: u8 = peek(wheel + FLAGS)?;
        let data: u64 = peek(wheel + DRIVE_DATA)?;
        let share: f32 = if data > 0x10000 { peek(data + 8)? } else { 0.0 };
        if flags & DRIVEN == 0 || share <= 0.0 {
            continue;
        }
        let contacts: u32 = peek(wheel + CONTACTS)?;
        let spin: f32 = peek(wheel + SPIN)?;
        let radius: f32 = peek(wheel + RADIUS)?;
        let along: f32 = peek(wheel + ROAD_ALONG)?;
        if contacts == 0 || contacts > 16 || !(0.1..=3.0).contains(&radius) || !spin.is_finite() || !along.is_finite() {
            continue;
        }
        if (spin * radius).abs() > 300.0 || along.abs() > 300.0 {
            continue;
        }
        rolling += spin * radius;
        road += along;
        n += 1;
    }
    (n > 0).then(|| (rolling / n as f32, road / n as f32))
}
