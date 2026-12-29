//! The user's own rims (put in by the program: `cars\addon.rs` gives the game their files and records), in
//! every garage's list of rims.
//!
//! The garage lists the rims of the groups a car's kit names. Ours are in no group: they join the list as it is
//! made (`kits.rs`), on every car that has rims to choose from. Each goes under one of the shop's own rims that no
//! car is offered (its price tag; free as the rest is, `free.rs`), whose name in the garage is then the user's.

use std::sync::atomic::{AtomicU64, Ordering::Relaxed};
use std::sync::OnceLock;

use super::peek;

/// The rims' category.
pub(crate) const CATEGORY: u32 = 0x5fbd_8e4d;
/// Our own section in the garage's list of rims (beside "Alloy", "Dish"...), and its group of rims.
pub(crate) const SECTION: u32 = 0xcb8b_eef4;
pub(crate) const GROUP: u32 = 0xe016_9621;
/// The game's native that gives the rims of a group: `(group) -> (keys, count and their size)`.
pub(crate) const GROUP_KEYS: u32 = 0x4A8_4790;

struct Rim {
    key: u32,
    item: u32,
    /// Its name as the garage writes it: with an Arabic font in the game, and without one.
    names: [&'static [u64; 2]; 2],
}

fn all() -> &'static [Rim] {
    static ALL: OnceLock<Vec<Rim>> = OnceLock::new();
    // (a name can be asked for before the rims are read: nothing is kept until they are there)
    if crate::cars::addon::rims().is_empty() {
        return &[];
    }
    ALL.get_or_init(|| {
        crate::cars::addon::rims()
            .iter()
            .map(|r| {
                // (a name in letters the game's own font has not: its folder's words stand for it)
                let plain = if r.title.is_ascii() { r.title.clone() } else { r.name.trim_start_matches("cvm_").replace('_', " ").to_uppercase() };
                let arabic = if r.title.is_ascii() { r.title.clone() } else { super::arabic::shape(&r.title) };
                Rim { key: r.key, item: r.item, names: [super::stickers::text_object(&plain), super::stickers::text_object(&arabic)] }
            })
            .collect()
    })
}

/// The mod keys that join the list of rims.
pub(crate) fn entries() -> Vec<u32> {
    all().iter().map(|r| r.key).collect()
}

/// The rims of our section, as the game's native gives a group's: where their keys are, how many, four bytes each.
pub(crate) fn group() -> Option<[u64; 2]> {
    static KEYS: OnceLock<Vec<u32>> = OnceLock::new();
    if all().is_empty() {
        return None;
    }
    let keys = KEYS.get_or_init(entries);
    Some([keys.as_ptr() as u64, keys.len() as u64 | 4 << 32])
}

/// The game's natives that tell what a shop item is: `(item, where to, ..)`; the vehicle mod it gives is at [`GIVES`].
pub(crate) const ITEM: [u32; 2] = [0x3E8_CF10, 0x3E8_CE50];
const GIVES: u64 = 0x18;

/// A shop item was just told: one of ours gives the user's rim (what is shown on the car, and what is bought).
pub(crate) fn item_told(item: u32, out: u64) {
    let Some(r) = all().iter().find(|r| r.item == item) else { return };
    if super::pointer_ok(out) && peek::<u32>(out) == Some(item) && peek::<u32>(out + GIVES).is_some_and(|k| k != 0) {
        // SAFETY: the script's own place for the answer, filled by the native just before.
        unsafe { ((out + GIVES) as *mut u32).write_unaligned(r.key) };
    }
}

/// The section's name.
fn section() -> u64 {
    static NAMES: OnceLock<[&'static [u64; 2]; 2]> = OnceLock::new();
    NAMES.get_or_init(|| [super::stickers::text_object("MY RIMS"), super::stickers::text_object(&super::arabic::shape("جنوطي"))])[usize::from(super::arabic::on())].as_ptr() as u64
}

/// The text object of a shop item one of ours goes under.
pub(crate) fn label(key: u32) -> Option<u64> {
    if key == SECTION || key == GROUP {
        return (!all().is_empty()).then(section);
    }
    let r = all().iter().find(|r| r.item == key)?;
    ASKED.store(u64::from(key), Relaxed);
    Some(r.names[usize::from(super::arabic::on())].as_ptr() as u64)
}

/// The last name asked for (the self-test looks at it).
pub(crate) static ASKED: AtomicU64 = AtomicU64::new(0);

// ---- The pictures in the list ---------------------------------------------------------------------------
//
// The game draws a shop item's tile from its map of pictures: item -> the name of a texture in its texture database.
// The items ours go under are not in that map, so it drew nothing. Each of ours is put in the map with one of the
// database's own pictures that nothing in the game names, and the reads of that picture get the user's.

/// The user's picture of a rim, in its folder: 256x256 pixels of four bytes, made by the program.
pub(crate) const TILE: &str = "tile.rgba";

/// Pictures of rims in `ttdb_ui.ttpf` that no item, no list and no map of the game names (GTA VI Xbox 1.0.2.1): the
/// texture's name, and its two pieces (the small level, the big one): place in the file, bytes to the next piece.
#[allow(clippy::type_complexity, clippy::unreadable_literal)]
static SPARE: [(u64, (u64, u32), (u64, u32)); 34] = [
    (0x1235358247864d31, (0x39e8c00, 0x2b00), (0x39eb700, 0x9900)),
    (0x661aff265d2263d4, (0x146d5200, 0x2400), (0x146d7600, 0x8600)),
    (0x9cadd25116a65750, (0x1e73ba00, 0x2400), (0x1e73de00, 0x8600)),
    (0x67e555b929195cb8, (0x14d8a800, 0x2400), (0x14d8cc00, 0x8500)),
    (0x54d5e40b1be946e2, (0x10e4a000, 0x2400), (0x10e4c400, 0x8600)),
    (0xb8ac75d1b522a012, (0x24049700, 0x2400), (0x2404bb00, 0x8600)),
    (0xe501adf5cf18573d, (0x2d07b500, 0x2400), (0x2d07d900, 0x8700)),
    (0x791b2c84d20845eb, (0x17dc9800, 0x2500), (0x17dcbd00, 0x8900)),
    (0x01890cd165ce6e35, (0x61b300, 0x2a00), (0x61dd00, 0xa300)),
    (0x0aa2cd9702051d60, (0x2024300, 0x2a00), (0x2026d00, 0x9600)),
    (0x0d1bba42fbaa58a3, (0x27ef000, 0x2400), (0x27f1400, 0x8600)),
    (0x21547890efb3f6aa, (0x69e0e00, 0x2b00), (0x69e3900, 0x8d00)),
    (0x2bdd0cf9cd5091b1, (0x8db3800, 0x2900), (0x8db6100, 0x8d00)),
    (0x34498f1e3446f0c5, (0xa92bb00, 0x2400), (0xa92df00, 0x8400)),
    (0x3607d9ebdbf649e2, (0xaedee00, 0x2400), (0xaee1200, 0x8500)),
    (0x375b1365bee48764, (0xb2b3000, 0x2a00), (0xb2b5a00, 0x9600)),
    (0x39897579716e2c9a, (0xb82f200, 0x2a00), (0xb831c00, 0x9a00)),
    (0x3a59c2ce6e2cf4c0, (0xbb9f200, 0x2a00), (0xbba1c00, 0x9700)),
    (0x4bf9fdd1cb0a28ff, (0xf187300, 0x2a00), (0xf189d00, 0x9700)),
    (0x597a1a491918eacd, (0x11db9300, 0x2a00), (0x11dbbd00, 0x9600)),
    (0x5d39a4cd0bb58e02, (0x129cb600, 0x1d00), (0x129cd300, 0x6200)),
    (0x64477d5ce8899b72, (0x141ded00, 0x2a00), (0x141e1700, 0xa100)),
    (0x7df887dae21357ec, (0x18dcdc00, 0x2400), (0x18dd0000, 0x8300)),
    (0x89bfef301b11dd2d, (0x1b141700, 0x2a00), (0x1b144100, 0x9700)),
    (0x942383c5e2cd4137, (0x1cf90000, 0x2a00), (0x1cf92a00, 0x9600)),
    (0x986d6244aad96b37, (0x1dac8000, 0x2a00), (0x1dacaa00, 0x9600)),
    (0xa75cfb615c6159c3, (0x20ad7900, 0x2a00), (0x20ada300, 0x9600)),
    (0xbdf74748ffdf0455, (0x2532ff00, 0x2a00), (0x25332900, 0x9600)),
    (0xc6e2a63793960aee, (0x27112100, 0x2a00), (0x27114b00, 0x9600)),
    (0xd6ed5dc62a31650f, (0x2a3abd00, 0x2900), (0x2a3ae600, 0x9000)),
    (0xd7031f1fe1c05aed, (0x2a3fc600, 0x2c00), (0x2a3ff200, 0x9600)),
    (0xd85422f67e92e205, (0x2a8bd600, 0x2a00), (0x2a8c0000, 0x9600)),
    (0xe14047850f324e15, (0x2c1f9b00, 0x2a00), (0x2c1fc500, 0xa100)),
    (0xf46b771b0039f231, (0x301dd400, 0x2a00), (0x301dfe00, 0x9800)),
];
/// The pieces' bytes once read.
const SMALL: u32 = 0x4000;
const BIG: u32 = 0x1_0000;

/// Our pictures as the texture has them, the rim's number and its picture's bytes; made once.
static TILES: OnceLock<Vec<Option<&'static [u8]>>> = OnceLock::new();

/// Makes the rims' pictures ready (the stickers' worker: before a garage can be open).
pub(crate) fn prepare() {
    if TILES.get().is_some() || crate::cars::addon::rims().is_empty() {
        return;
    }
    let tiles: Vec<Option<&'static [u8]>> = crate::cars::addon::rims()
        .iter()
        .take(SPARE.len())
        .map(|r| {
            let rgba = std::fs::read(r.dir.join(TILE)).ok().filter(|b| b.len() == 256 * 256 * 4)?;
            Some(&*Box::leak(super::stickers::build(&super::stickers::TILE, &rgba).into_boxed_slice()))
        })
        .collect();
    tracing::info!(rims = tiles.len(), with = tiles.iter().flatten().count(), "rims: the pictures in the list");
    let _ = TILES.set(tiles);
}

/// The piece of a rim's picture a read asks for, if it is one of ours: (name, place, bytes).
pub(crate) fn piece(offset: u64, compressed: u32, size: u32) -> Option<(&'static str, u32, &'static [u8])> {
    if size != SMALL && size != BIG {
        return None;
    }
    let tiles = TILES.get()?;
    let (i, s) = SPARE.iter().enumerate().find(|(_, s)| if size == SMALL { s.1.0 == offset } else { s.2.0 == offset })?;
    let room = if size == SMALL { s.1.1 } else { s.2.1 };
    if compressed > room || compressed + 0x1000 < room {
        return None;
    }
    Some(("rim", if size == SMALL { 0 } else { SMALL }, (*tiles.get(i)?)?))
}

/// The game's map of pictures (its address, from the image's start): groups of 16, each 16 marks (the key's low seven
/// bits, or 0x80 for a free place) and 16 records of 0x28 bytes: the item, then at 0x10 the texture's name.
const PICTURES: u64 = 0x8D4_79F8;
const PLACE: u64 = 0x28;
const GROUP_SIZE: u64 = 0x290;
/// An item of the game's and its picture: how the map is known to be what it was.
const KNOWN: (u32, u64) = (0xd34c_5b63, 0xa2c8_7a1f_367e_0128);

/// Looks an item up as the game does: its record, or the first free place on the way (and its mark).
fn place(groups: u64, count: u32, key: u32) -> Option<Result<u64, (u64, u64)>> {
    let mut g = (key >> 7) & (count - 1);
    for _ in 0..count.min(64) {
        let at = groups + u64::from(g) * GROUP_SIZE;
        let marks = peek::<[u8; 16]>(at)?;
        for (i, m) in (0u64..).zip(marks) {
            if m == (key & 0x7f) as u8 && peek::<u32>(at + 16 + i * PLACE)? == key {
                return Some(Ok(at + 16 + i * PLACE));
            }
        }
        if let Some(i) = marks.iter().position(|m| *m == 0x80) {
            return Some(Err((at + 16 + i as u64 * PLACE, at + i as u64)));
        }
        g = (g + 1) & (count - 1);
    }
    None
}

/// Puts our items in the game's map of pictures, if they are not in it (as a garage asks for our rims, before it draws them).
pub(crate) fn pictures() {
    let (Some(tiles), b) = (TILES.get(), super::base()) else { return };
    if b == 0 || tiles.is_empty() {
        return;
    }
    let done = (|| {
        let map = peek::<u64>(b + PICTURES).filter(|&p| super::pointer_ok(p))?;
        let (count, used, groups) = (peek::<u32>(map)?, peek::<u32>(map + 4)?, peek::<u64>(map + 8).filter(|&p| super::pointer_ok(p))?);
        // (only a map of the known form with room to spare is touched)
        if !count.is_power_of_two() || !(64..=0x1_0000).contains(&count) || used > count * 13 {
            return None;
        }
        let Ok(known) = place(groups, count, KNOWN.0)? else { return None };
        if peek::<u64>(known + 0x10)? != KNOWN.1 {
            return None;
        }
        let mut new = 0;
        for (i, r) in all().iter().enumerate().take(tiles.len()) {
            if tiles[i].is_none() {
                continue;
            }
            let Err((at, mark)) = place(groups, count, r.item)? else { continue };
            let mut record = [0u8; PLACE as usize];
            record[..4].copy_from_slice(&r.item.to_le_bytes());
            record[0x10..0x18].copy_from_slice(&SPARE[i].0.to_le_bytes());
            // SAFETY: a free place of the game's own map, which its readers skip until the mark says it is taken: the
            // record goes first.
            unsafe {
                std::ptr::copy_nonoverlapping(record.as_ptr(), at as *mut u8, record.len());
                (*(mark as *const std::sync::atomic::AtomicU8)).store((r.item & 0x7f) as u8, std::sync::atomic::Ordering::Release);
            }
            new += 1;
        }
        if new > 0 {
            // SAFETY: the map's own count of its records.
            unsafe { (*((map + 4) as *const std::sync::atomic::AtomicU32)).fetch_add(new, Relaxed) };
            tracing::info!(new, used, count, "rims: in the game's map of pictures");
        }
        Some(())
    })();
    static TOLD: std::sync::atomic::AtomicBool = std::sync::atomic::AtomicBool::new(false);
    if done.is_none() && !TOLD.swap(true, Relaxed) {
        tracing::warn!("rims: the game's map of pictures is not in the known form: the rims have no pictures in the list");
    }
}
