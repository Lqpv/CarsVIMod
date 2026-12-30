//! The in-game menu. A key (Home) and buttons of the pad (R1 + Right) open and close it, both chosen in the program
//! (menu.ini: `openkey=`, `openpad=`, see [`Opener`]; `MANUAL6_MENU_KEY`: a virtual-key code that goes before it);
//! while it is open the arrow keys or the D-pad pick a row and change it, Enter or A changes it too, and
//! Escape, Backspace or B close it. Neither the keys nor the pad's buttons the menu uses reach the game
//! while it is open (larp turns the arrows into the D-pad, whose Up is the phone), nor after it closed while
//! they are still held.
//!
//! The menu's state goes to `Larp\logs\manual6-menu.txt` for the display (Menu.cs draws it, in the app's
//! language); the gauge's settings to `%LOCALAPPDATA%\ManualVI\gauge.ini`, which ManualVI.exe writes too.
//!
//! Three pages: the main one (driving, the garage, rows that open the others: Enter, Right or A, and the
//! language last), the gauge's (with the performance panel's rows) and the menu's own (its place and size, in
//! `%LOCALAPPDATA%\ManualVI\menu.ini`). Escape, Backspace or B go back from those.
//!
//! New rows: a variant in [`Row`], its place in [`MAIN`] or [`GAUGE`], what Left / Right do in [`Menu::change`], its
//! value in [`Menu::write_state`], and its label and values in Menu.cs.

use std::path::PathBuf;
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicI32, AtomicU32, Ordering::Relaxed};
use std::time::{Duration, Instant};

use crate::manual_gearbox;
use crate::manual_gearbox::drive;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Nav {
    Up,
    Down,
    Left,
    Right,
    Ok,
    Back,
    Toggle,
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
enum Row {
    /// Opens the page of the installed cars (the cars Czft put in the runner): one is put before the player.
    Cars,
    Drive,
    Manual,
    /// Quick shift (menu.ini `quickshift=1`): in manual the press shifts, the gear is in at once, and any gear
    /// goes in at any speed.
    QuickShift,
    /// All that helps a slide backwards, kept with the car's balance (menu.ini `slide=0`: off, the game's own way,
    /// for every car whose balance does not say).
    SlideAid,
    /// Every style's options and the drift setup in any garage (menu.ini `kits=0`: the game's own lists).
    Kits,
    /// Nothing to pay in a garage (menu.ini `free=1`; off unless asked).
    Free,
    /// Garages take any vehicle, police and army ones too (menu.ini `anycar=0`: only those the game lets in).
    AnyCar,
    /// The garage's ride height row and the heights set (menu.ini `height=0`: off, the cars' own heights).
    Height,
    /// The garage's wheel position row and the positions set (menu.ini `wheelpos=0`: off, the cars' own).
    WheelPos,
    /// The garage's tyre size row and the sizes set (menu.ini `tyresize=0`: off, the cars' own).
    TyreSize,
    /// The performance panel on / off, its power and torque on / off, and a reset of the figures: on the gauge's page.
    PerfShow,
    /// The engine's power and torque in the panel (gauge.ini `power=0`: hidden).
    PerfPower,
    PerfReset,
    /// The game's garage tuning menu where the car stands (experimental; locked until the game is ready).
    Garage,
    /// Opens the garage's page: the garage menu and this mod's garage options.
    GaragePage,
    /// Opens the car's balance page (`manual_gearbox::balance`), which begins with the saved ones.
    Balance,
    BalSetup,
    /// Saves the balance in use with a name (opens [`Page::BalName`]).
    BalNew,
    /// Opens the page of the saved one in use: the changes put into it, its name, taking it away.
    BalSaves,
    BalUpdate,
    BalRename,
    BalDelete,
    /// The game's own drift setup put on the car, or taken off.
    BalKit,
    BalWeight,
    BalSusp,
    BalTyre,
    BalDiff,
    /// The balance's figures, in the order `balance::change` takes them (f front, r rear).
    BalCg,
    BalFore,
    BalSide,
    BalLean,
    BalGripF,
    BalGripR,
    BalSpringF,
    BalSpringR,
    BalBumpF,
    BalBumpR,
    BalRebF,
    BalRebR,
    BalRollF,
    BalRollR,
    BalDiffF,
    BalDiffR,
    BalDiffC,
    /// The game's own turning of a stuck or flying car with the steering.
    BalHelp,
    /// How much of the steering's catch on two wheels, which the game takes away, is given back.
    BalCatch,
    /// Opens the gauge's page.
    Gauge,
    /// Opens the menu's own page.
    Menu,
    MenuLang,
    /// The garage's rows of this mod in Arabic (menu.ini `garagear=1`; needs an Arabic translation mod's font).
    GarageAr,
    MenuPlace,
    MenuSize,
    Show,
    Style,
    Theme,
    Size,
    Opacity,
    Place,
    /// Small moves from the place: right (+) / left, up (+) / down, in steps of [`NUDGE`].
    GaugeX,
    GaugeY,
    Units,
    MenuX,
    MenuY,
}

const MAIN: [Row; 10] = [
    Row::Cars,
    Row::Drive,
    Row::Manual,
    Row::QuickShift,
    Row::Balance,
    Row::Garage,
    Row::GaragePage,
    Row::Gauge,
    Row::Menu,
    Row::MenuLang,
];
/// The garage's page.
const GARAGE_ROWS: [Row; 7] =
    [Row::Kits, Row::Free, Row::AnyCar, Row::Height, Row::WheelPos, Row::TyreSize, Row::GarageAr];
/// (The last three stand under a heading of their own, the game's systems: Menu.cs, `Section`.)
const BALANCE_ROWS: [Row; 11] = [
    Row::BalSetup, Row::BalNew, Row::BalSaves, Row::BalKit, Row::BalWeight, Row::BalTyre, Row::BalDiff, Row::BalSusp,
    Row::SlideAid, Row::BalHelp, Row::BalCatch,
];
const BAL_SAVES_ROWS: [Row; 3] = [Row::BalUpdate, Row::BalRename, Row::BalDelete];
const BAL_WEIGHT_ROWS: [Row; 3] = [Row::BalCg, Row::BalFore, Row::BalSide];
const BAL_SUSP_ROWS: [Row; 8] =
    [Row::BalSpringF, Row::BalSpringR, Row::BalBumpF, Row::BalBumpR, Row::BalRebF, Row::BalRebR, Row::BalRollF, Row::BalRollR];
const BAL_TYRE_ROWS: [Row; 3] = [Row::BalGripF, Row::BalGripR, Row::BalLean];
const BAL_DIFF_ROWS: [Row; 3] = [Row::BalDiffF, Row::BalDiffR, Row::BalDiffC];
const MENU_ROWS: [Row; 4] = [Row::MenuSize, Row::MenuPlace, Row::MenuX, Row::MenuY];
/// The moves' range in steps; a step is half a percent of the screen (Gauges.cs, Menu.cs).
const NUDGE: i32 = 80;
const GAUGE: [Row; 12] = [
    Row::Show,
    Row::Style,
    Row::Theme,
    Row::Size,
    Row::Opacity,
    Row::Units,
    Row::PerfShow,
    Row::PerfPower,
    Row::PerfReset,
    Row::Place,
    Row::GaugeX,
    Row::GaugeY,
];

const STYLES: [&str; 5] = ["dual", "round", "digital", "sport", "minimal"];
const THEMES: [&str; 6] = ["purple", "blue", "red", "green", "white", "gold"];
/// The colour when none was chosen: white (as Gauges.cs).
const THEME_DEFAULT: usize = 4;
const PLACES: [&str; 6] = ["br", "bl", "tr", "tl", "bc", "tc"];
const UNITS: [&str; 2] = ["kmh", "mph"];
/// Size and opacity in percent, steps of 10.
const SIZE: (i32, i32) = (50, 160);
const OPACITY: (i32, i32) = (30, 100);
const LANGS: [&str; 2] = ["ar", "en"];
/// The menu's place: left, middle, right of the screen.
const MENU_PLACES: [&str; 3] = ["left", "center", "right"];
const MENU_SIZE: (i32, i32) = (70, 150);

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
enum Page {
    Main,
    Garage,
    Balance,
    BalSaves,
    /// A name being typed ([`naming`]), on the keyboard or with the letters on the page.
    BalName,
    BalWeight,
    BalSusp,
    BalTyre,
    BalDiff,
    Gauge,
    Menu,
    /// The installed cars: its rows are the cars themselves (`crate::cars::menu`), not [`Row`]s.
    Cars,
}

/// The cars shown at a time on their page (the display fits its rows to the screen and does not scroll).
const CARS_SHOWN: usize = 10;

/// A settings file of ManualVI's (gauge.ini, menu.ini) as read: its lines kept (comments and keys we do not
/// know), ours changed in place.
struct Ini {
    name: &'static str,
    lines: Vec<String>,
}

fn app_dir() -> Option<PathBuf> {
    std::env::var_os("LOCALAPPDATA").map(|d| PathBuf::from(d).join("ManualVI"))
}

impl Ini {
    fn path(&self) -> Option<PathBuf> {
        app_dir().map(|d| d.join(self.name))
    }

    fn load(name: &'static str) -> Self {
        let mut ini = Self { name, lines: Vec::new() };
        let text = ini.path().and_then(|p| std::fs::read_to_string(p).ok()).unwrap_or_default();
        ini.lines = text.trim_start_matches('\u{feff}').lines().map(str::to_owned).collect();
        ini
    }

    fn get(&self, key: &str) -> Option<&str> {
        self.lines.iter().rev().find_map(|l| {
            let (k, v) = l.split_once('=')?;
            k.trim().eq_ignore_ascii_case(key).then(|| v.trim())
        })
    }

    fn set(&mut self, key: &str, value: &str) {
        let line = format!("{key}={value}");
        match self.lines.iter_mut().find(|l| l.split_once('=').is_some_and(|(k, _)| k.trim().eq_ignore_ascii_case(key))) {
            Some(l) => *l = line,
            None => self.lines.push(line),
        }
    }

    /// A move (`dx`, `dy`): one step that way, or back to 0 (`reset`: Enter / A).
    fn nudge(&mut self, key: &str, dir: i32, reset: bool) {
        let v = if reset { 0 } else { (self.steps(key) + dir).clamp(-NUDGE, NUDGE) };
        self.set(key, &v.to_string());
    }

    fn steps(&self, key: &str) -> i32 {
        self.get(key).and_then(|v| v.parse::<i32>().ok()).unwrap_or(0).clamp(-NUDGE, NUDGE)
    }

    fn pick(&self, key: &str, from: &[&str], default: usize) -> usize {
        self.get(key).and_then(|v| from.iter().position(|x| *x == v)).unwrap_or(default)
    }

    fn percent(&self, key: &str, range: (i32, i32), default: i32) -> i32 {
        let v = self.get(key).and_then(|v| v.parse::<f32>().ok()).map_or(default, |f| (f * 100.0).round() as i32);
        v.clamp(range.0, range.1)
    }

    /// Where the gauge is: a corner or edge's index, or `None` for a place dragged in the app.
    fn place(&self) -> Option<usize> {
        match self.get("place") {
            Some("custom") => None,
            Some(p) => Some(PLACES.iter().position(|x| *x == p).unwrap_or(0)),
            // Before "place": a dragged gauge kept its X and Y.
            None => {
                let xy = |k| self.get(k).and_then(|v| v.parse::<f32>().ok()).unwrap_or(-1.0);
                if xy("x") >= 0.0 && xy("y") >= 0.0 { None } else { Some(0) }
            }
        }
    }

    /// When the file was last written.
    fn time(&self) -> Option<std::time::SystemTime> {
        std::fs::metadata(self.path()?).and_then(|m| m.modified()).ok()
    }

    fn save(&self) {
        let Some(path) = self.path() else { return };
        if let Some(dir) = path.parent() {
            let _ = std::fs::create_dir_all(dir);
        }
        let mut text = self.lines.join("\r\n");
        text.push_str("\r\n");
        let tmp = path.with_extension("tmp");
        if std::fs::write(&tmp, text).is_ok() {
            let _ = std::fs::rename(&tmp, &path);
        }
    }
}

struct Menu {
    open: bool,
    sel: usize,
    /// On the gauge's page.
    page: Page,
    gauge: Ini,
    /// menu.ini.
    look: Ini,
    /// Something to write: the menu's file, gauge.ini, menu.ini.
    state_dirty: bool,
    gauge_dirty: bool,
    look_dirty: bool,
    /// The balance name being typed, what was wrong with it, and that a press more takes the saved one away.
    typed: Typed,
    said: &'static str,
    sure: bool,
    /// A car was asked for from this opening of the menu, which closes when it comes.
    waiting: bool,
    /// menu.ini's time as last read or written here: another one means the program changed it.
    look_time: Option<std::time::SystemTime>,
}

/// The app's language (settings.txt `Lang=`): the menu's until it is given one.
fn app_lang() -> &'static str {
    let text = app_dir().and_then(|d| std::fs::read_to_string(d.join("settings.txt")).ok()).unwrap_or_default();
    let en = text.lines().any(|l| l.trim_start_matches('\u{feff}').trim() == "Lang=en");
    if en { "en" } else { "ar" }
}

static MENU: Mutex<Option<Menu>> = Mutex::new(None);
/// Open, for the pad filter (no lock while closed).
static OPEN: AtomicBool = AtomicBool::new(false);

fn cycle(i: usize, n: usize, dir: i32) -> usize {
    (i as i32 + dir).rem_euclid(n as i32) as usize
}

impl Menu {
    fn new() -> Self {
        let mut m = Self::with(Ini::load("gauge.ini"), Ini::load("menu.ini"));
        m.look_time = m.look.time();
        m.apply();
        m
    }

    /// menu.ini's settings given to the parts of the mod they are for.
    fn apply(&self) {
        let m = self;
        set_opener(&Opener::read(&m.look));
        manual_gearbox::set_quick_shift(m.quick_shift());
        manual_gearbox::set_slide_aid(m.slide_aid());
        manual_gearbox::kits::set_on(m.kits());
        manual_gearbox::free::set_on(m.free());
        manual_gearbox::free::set_any_car(m.any_car());
        manual_gearbox::susp::set_on(m.height(), m.wheel_pos(), m.tyre_size());
        manual_gearbox::arabic::set_on(m.garage_ar());
        manual_gearbox::susp::apply_language();
    }

    /// Now and then: menu.ini changed by the program is taken at once, with the game running.
    fn reread(&mut self) {
        let time = self.look.time();
        if self.look_dirty || time.is_none() || time == self.look_time {
            return;
        }
        let fresh = Ini::load("menu.ini");
        self.look_time = time;
        if fresh.lines.is_empty() || fresh.lines == self.look.lines {
            return;
        }
        self.look = fresh;
        self.apply();
        self.state_dirty = true;
        tracing::info!("manual6: menu.ini was changed from outside: taken");
    }

    /// Writes menu.ini. How the menu opens is the program's to say: what the file has of it now stays.
    fn save_look(&mut self) {
        let disk = Ini::load("menu.ini");
        for key in ["openkey", "openpad"] {
            if let Some(v) = disk.get(key).map(str::to_owned) {
                self.look.set(key, &v);
            }
        }
        self.look.save();
        self.look_time = self.look.time();
        set_opener(&Opener::read(&self.look));
    }

    /// The car asked for came: the menu gets out of the way.
    fn tick(&mut self) {
        if self.open && self.waiting && crate::cars::menu::said().word == "made" {
            self.waiting = false;
            self.open = false;
            self.page = Page::Main;
            self.sel = 0;
            OPEN.store(false, Relaxed);
            self.state_dirty = true;
        }
    }

    /// The garage's rows in Arabic (off unless menu.ini says `garagear=1`).
    fn garage_ar(&self) -> bool {
        self.look.get("garagear") == Some("1")
    }

    /// The garage's ride height (on unless menu.ini says `height=0`).
    fn height(&self) -> bool {
        self.look.get("height") != Some("0")
    }

    /// The garage's wheel position (on unless menu.ini says `wheelpos=0`).
    fn wheel_pos(&self) -> bool {
        self.look.get("wheelpos") != Some("0")
    }

    /// The garage's tyre size (on unless menu.ini says `tyresize=0`).
    fn tyre_size(&self) -> bool {
        self.look.get("tyresize") != Some("0")
    }

    /// The backward slide's helpers on (on unless menu.ini says `slide=0`).
    fn slide_aid(&self) -> bool {
        self.look.get("slide") != Some("0")
    }

    /// Nothing to pay in a garage (off unless menu.ini says `free=1`).
    fn free(&self) -> bool {
        self.look.get("free") == Some("1")
    }

    /// Garages take any vehicle (on unless menu.ini says `anycar=0`).
    fn any_car(&self) -> bool {
        self.look.get("anycar") != Some("0")
    }

    /// Every garage option open (on unless menu.ini says `kits=0`).
    fn kits(&self) -> bool {
        self.look.get("kits") != Some("0")
    }

    /// Quick shift on (off unless menu.ini says `quickshift=1`).
    fn quick_shift(&self) -> bool {
        self.look.get("quickshift") == Some("1")
    }

    fn with(gauge: Ini, look: Ini) -> Self {
        Self { open: false, sel: 0, page: Page::Main, gauge, look, state_dirty: true, gauge_dirty: false, look_dirty: false, typed: Typed::default(), said: "", sure: false, waiting: false, look_time: None }
    }

    fn rows(&self) -> &'static [Row] {
        match self.page {
            Page::Main => &MAIN,
            Page::Garage => &GARAGE_ROWS,
            Page::Balance => &BALANCE_ROWS,
            Page::BalSaves => &BAL_SAVES_ROWS,
            Page::BalWeight => &BAL_WEIGHT_ROWS,
            Page::BalSusp => &BAL_SUSP_ROWS,
            Page::BalTyre => &BAL_TYRE_ROWS,
            Page::BalDiff => &BAL_DIFF_ROWS,
            Page::Gauge => &GAUGE,
            Page::Menu => &MENU_ROWS,
            Page::Cars | Page::BalName => &[],
        }
    }

    fn press(&mut self, nav: Nav) {
        if self.open && self.page == Page::Cars {
            let n = crate::cars::menu::titles().len();
            match nav {
                Nav::Up if n > 0 => self.sel = cycle(self.sel.min(n - 1), n, -1),
                Nav::Down if n > 0 => self.sel = cycle(self.sel.min(n - 1), n, 1),
                Nav::Ok | Nav::Right if n > 0 => {
                    // The menu stays, saying how it goes; once the car is there it gets out of the way (`tick`).
                    crate::cars::menu::spawn(self.sel.min(n - 1));
                    self.waiting = true;
                }
                Nav::Back => {
                    self.page = Page::Main;
                    self.sel = MAIN.iter().position(|r| *r == Row::Cars).unwrap_or(0);
                }
                Nav::Toggle => self.open = false,
                _ => {}
            }
            if !self.open {
                // (closed from this page: the next opening starts on the main one, whose rows the rest of this goes by)
                self.page = Page::Main;
                self.sel = 0;
            }
            OPEN.store(self.open, Relaxed);
            self.state_dirty = true;
            return;
        }
        if self.open && self.page == Page::BalName {
            match nav {
                Nav::Up => self.typed.go(0, -1),
                Nav::Down => self.typed.go(0, 1),
                Nav::Left => self.typed.go(-1, 0),
                Nav::Right => self.typed.go(1, 0),
                Nav::Ok => {
                    if self.typed.press() {
                        self.name_done();
                    }
                }
                Nav::Back => self.leave_name(),
                Nav::Toggle => {
                    self.leave_name();
                    self.open = false;
                }
            }
            OPEN.store(self.open, Relaxed);
            self.state_dirty = true;
            return;
        }
        if matches!(self.page, Page::Cars | Page::BalName) {
            self.page = Page::Main;
            self.sel = 0;
        }
        let sure = std::mem::take(&mut self.sure);
        let rows = self.rows();
        let row = rows[self.sel.min(rows.len() - 1)];
        let opens = match row {
            Row::GaragePage => Some(Page::Garage),
            Row::Balance => Some(Page::Balance),
            Row::BalSaves => Some(Page::BalSaves),
            Row::BalWeight => Some(Page::BalWeight),
            Row::BalSusp => Some(Page::BalSusp),
            Row::BalTyre => Some(Page::BalTyre),
            Row::BalDiff => Some(Page::BalDiff),
            Row::Gauge => Some(Page::Gauge),
            Row::Menu => Some(Page::Menu),
            Row::Cars => Some(Page::Cars),
            _ => None,
        };
        match nav {
            Nav::Toggle if !self.open => {
                // gauge.ini may have changed since (ManualVI.exe, a hand edit).
                self.gauge = Ini::load("gauge.ini");
                crate::cars::menu::hush();
                self.waiting = false;
                self.open = true;
                self.page = Page::Main;
                self.sel = 0;
            }
            Nav::Back if self.open && self.page != Page::Main => {
                let (from, to) = match self.page {
                    Page::Gauge => (Row::Gauge, Page::Main),
                    Page::Garage => (Row::GaragePage, Page::Main),
                    Page::Balance => (Row::Balance, Page::Main),
                    Page::BalSaves => (Row::BalSaves, Page::Balance),
                    Page::BalWeight => (Row::BalWeight, Page::Balance),
                    Page::BalSusp => (Row::BalSusp, Page::Balance),
                    Page::BalTyre => (Row::BalTyre, Page::Balance),
                    Page::BalDiff => (Row::BalDiff, Page::Balance),
                    _ => (Row::Menu, Page::Main),
                };
                self.page = to;
                self.sel = self.rows().iter().position(|r| *r == from).unwrap_or(0);
            }
            Nav::Toggle | Nav::Back => self.open = false,
            _ if !self.open => return,
            Nav::Up => self.sel = cycle(self.sel, rows.len(), -1),
            Nav::Down => self.sel = cycle(self.sel, rows.len(), 1),
            Nav::Right | Nav::Ok if opens.is_some() => {
                self.page = opens.unwrap_or(Page::Main);
                self.sel = 0;
            }
            Nav::Left if opens.is_some() => {}
            Nav::Ok if row == Row::BalNew => self.start_name(false),
            Nav::Ok if row == Row::BalRename => self.start_name(true),
            Nav::Ok if row == Row::BalUpdate => {
                manual_gearbox::balance::update();
            }
            Nav::Ok if row == Row::BalDelete => {
                // (asked twice: it does not come back)
                if sure {
                    manual_gearbox::balance::remove();
                } else {
                    self.sure = manual_gearbox::balance::has_car() && manual_gearbox::balance::chosen_name().is_some();
                }
            }
            Nav::Left | Nav::Right if matches!(row, Row::BalNew | Row::BalRename | Row::BalUpdate | Row::BalDelete) => {}
            Nav::Left => self.change(row, -1, false),
            Nav::Right => self.change(row, 1, false),
            Nav::Ok => self.change(row, 1, true),
        }
        OPEN.store(self.open, Relaxed);
        self.state_dirty = true;
    }

    /// The page where a name is typed: for the balance in use, or (`again`) another for the saved one.
    fn start_name(&mut self, again: bool) {
        use manual_gearbox::balance;
        let en = self.lang() == "en";
        let name = if again { balance::chosen_name() } else { Some(balance::new_name(if en { "Setup" } else { "وزنية" })) };
        let (Some(name), true) = (name, balance::has_car()) else { return };
        self.typed = Typed { name, again, fresh: !again, latin: en, model: balance::model(), ..Typed::default() };
        self.said = "";
        self.page = Page::BalName;
        NAMING.store(true, Relaxed);
    }

    fn leave_name(&mut self) {
        NAMING.store(false, Relaxed);
        let (page, row) = if self.typed.again { (Page::BalSaves, Row::BalRename) } else { (Page::Balance, Row::BalSetup) };
        self.page = page;
        self.sel = self.rows().iter().position(|r| *r == row).unwrap_or(0);
    }

    /// The name is given; the page stays, saying why, when it cannot be.
    fn name_done(&mut self) {
        let name = self.typed.name.trim();
        self.said = if name.is_empty() {
            "empty"
        } else if manual_gearbox::balance::model() != self.typed.model {
            // (another car since)
            "nocar"
        } else {
            manual_gearbox::balance::name(name, self.typed.again).err().unwrap_or("")
        };
        if self.said.is_empty() {
            self.leave_name();
        }
    }

    /// What the keyboard gave while a name is typed.
    fn key(&mut self, k: Typing) {
        match k {
            Typing::Text(t) => self.typed.add(&t),
            Typing::Erase => self.typed.erase(),
            // Enter: the letter chosen with the arrows, else the name is done.
            Typing::Enter if self.typed.moved => return self.press(Nav::Ok),
            Typing::Enter => self.name_done(),
            Typing::Move(nav) => {
                self.press(nav);
                self.typed.moved = true;
            }
            Typing::Leave => self.leave_name(),
        }
        self.state_dirty = true;
    }

    fn lang(&self) -> &'static str {
        self.look.get("lang").and_then(|l| LANGS.iter().find(|x| **x == l).copied()).unwrap_or_else(app_lang)
    }

    /// One step of a row's value; `wrap`: past the end starts again (Enter / A), else it stops there.
    fn change(&mut self, row: Row, dir: i32, wrap: bool) {
        let step = |v: i32, range: (i32, i32)| {
            let n = v + 10 * dir;
            if n > range.1 && wrap { range.0 } else { n.clamp(range.0, range.1) }
        };
        if matches!(row, Row::Show | Row::Style | Row::Theme | Row::Units | Row::Size | Row::Opacity | Row::Place | Row::GaugeX | Row::GaugeY) {
            self.change_gauge(row, dir, wrap, step);
            self.gauge_dirty = true;
            return;
        }
        match row {
            Row::Drive => {
                let next = drive::step(drive::WANTED.load(Relaxed), dir, drive::OWN.load(Relaxed));
                drive::WANTED.store(next, Relaxed);
                tracing::info!(wanted = drive::name(next), "manual6: drive layout asked (menu)");
                manual_gearbox::balance::keep_drive();
                return;
            }
            Row::Manual => {
                manual_gearbox::set_manual(!manual_gearbox::manual_on());
                return;
            }
            Row::QuickShift => {
                let on = !self.quick_shift();
                self.look.set("quickshift", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::set_quick_shift(on);
                tracing::info!(on, "manual6: quick shift (menu)");
                return;
            }
            Row::SlideAid => {
                if manual_gearbox::balance::turn_slide(self.slide_aid()) {
                    tracing::info!(own = ?manual_gearbox::balance::slide(), "manual6: backward slide helpers, for this car (menu)");
                    return;
                }
                let on = !self.slide_aid();
                self.look.set("slide", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::set_slide_aid(on);
                tracing::info!(on, "manual6: backward slide helpers (menu)");
                return;
            }
            Row::Kits => {
                let on = !self.kits();
                self.look.set("kits", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::kits::set_on(on);
                tracing::info!(on, "manual6: every garage option open (menu)");
                return;
            }
            Row::Free => {
                let on = !self.free();
                self.look.set("free", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::free::set_on(on);
                tracing::info!(on, "manual6: nothing to pay in a garage (menu)");
                return;
            }
            Row::AnyCar => {
                let on = !self.any_car();
                self.look.set("anycar", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::free::set_any_car(on);
                tracing::info!(on, "manual6: garages take any vehicle (menu)");
                return;
            }
            Row::Height | Row::WheelPos | Row::TyreSize => {
                let key = match row {
                    Row::Height => "height",
                    Row::WheelPos => "wheelpos",
                    _ => "tyresize",
                };
                let on = self.look.get(key) == Some("0");
                self.look.set(key, if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::susp::set_on(self.height(), self.wheel_pos(), self.tyre_size());
                tracing::info!(on, key, "manual6: a garage row of ours (menu)");
                return;
            }
            Row::Gauge | Row::Menu | Row::Cars | Row::GaragePage | Row::Balance => return,
            Row::BalWeight | Row::BalSusp | Row::BalTyre | Row::BalDiff | Row::BalSaves => return,
            Row::BalNew | Row::BalUpdate | Row::BalRename | Row::BalDelete => return,
            Row::BalKit => {
                manual_gearbox::balance::turn_kit();
                return;
            }
            Row::BalSetup => {
                manual_gearbox::balance::change(usize::MAX, dir, wrap);
                return;
            }
            _ if (Row::BalCg as usize..=Row::BalCatch as usize).contains(&(row as usize)) => {
                manual_gearbox::balance::change(row as usize - Row::BalCg as usize, dir, wrap);
                return;
            }
            Row::PerfShow => {
                let on = self.gauge.get("perf") != Some("0");
                self.gauge.set("perf", if on { "0" } else { "1" });
                self.gauge_dirty = true;
                return;
            }
            Row::PerfPower => {
                let on = self.gauge.get("power") != Some("0");
                self.gauge.set("power", if on { "0" } else { "1" });
                self.gauge_dirty = true;
                return;
            }
            Row::Garage => {
                match manual_gearbox::shop::status() {
                    // Opened: this menu goes, so the garage's gets the pad.
                    1 | 5 | 6 => {
                        manual_gearbox::shop::open();
                        self.open = false;
                    }
                    2 | 3 => manual_gearbox::shop::cancel(),
                    _ => {}
                }
                return;
            }
            Row::PerfReset => {
                manual_gearbox::perf::reset();
                tracing::info!("manual6: performance figures reset (menu)");
                return;
            }
            Row::GarageAr => {
                let on = !self.garage_ar();
                self.look.set("garagear", if on { "1" } else { "0" });
                self.look_dirty = true;
                manual_gearbox::arabic::set_on(on);
                manual_gearbox::susp::apply_language();
                return;
            }
            Row::MenuLang => {
                let next = LANGS[cycle(LANGS.iter().position(|l| *l == self.lang()).unwrap_or(0), LANGS.len(), dir)];
                self.look.set("lang", next);
                self.look_dirty = true;
                return;
            }
            Row::MenuPlace => {
                let l = &mut self.look;
                l.set("place", MENU_PLACES[cycle(l.pick("place", &MENU_PLACES, 0), MENU_PLACES.len(), dir)]);
                // The moves were from the last place.
                l.set("dx", "0");
                l.set("dy", "0");
                self.look_dirty = true;
                return;
            }
            Row::MenuX | Row::MenuY => {
                self.look.nudge(if row == Row::MenuX { "dx" } else { "dy" }, dir, wrap);
                self.look_dirty = true;
                return;
            }
            Row::MenuSize => {
                let v = step(self.look.percent("size", MENU_SIZE, 100), MENU_SIZE);
                self.look.set("size", &format!("{:.1}", v as f32 / 100.0));
                self.look_dirty = true;
                return;
            }
            _ => {}
        }
    }

    fn change_gauge(&mut self, row: Row, dir: i32, wrap: bool, step: impl Fn(i32, (i32, i32)) -> i32) {
        let g = &mut self.gauge;
        match row {
            Row::Show => {
                let on = g.get("show") != Some("0");
                g.set("show", if on { "0" } else { "1" });
            }
            Row::Style => g.set("style", STYLES[cycle(g.pick("style", &STYLES, 0), STYLES.len(), dir)]),
            Row::Theme => g.set("theme", THEMES[cycle(g.pick("theme", &THEMES, THEME_DEFAULT), THEMES.len(), dir)]),
            Row::Units => g.set("units", UNITS[cycle(g.pick("units", &UNITS, 0), UNITS.len(), dir)]),
            Row::Size => {
                let v = step(g.percent("size", SIZE, 100), SIZE);
                g.set("size", &format!("{:.1}", v as f32 / 100.0));
            }
            Row::Opacity => {
                let v = step(g.percent("opacity", OPACITY, 100), OPACITY);
                g.set("opacity", &format!("{:.1}", v as f32 / 100.0));
            }
            Row::Place => {
                // From a dragged place, Right goes to the first corner, Left to the last.
                let next = match g.place() {
                    Some(i) => cycle(i, PLACES.len(), dir),
                    None if dir > 0 => 0,
                    None => PLACES.len() - 1,
                };
                g.set("place", PLACES[next]);
                g.set("dx", "0");
                g.set("dy", "0");
            }
            Row::GaugeX => g.nudge("dx", dir, wrap),
            Row::GaugeY => g.nudge("dy", dir, wrap),
            _ => {}
        }
    }

    /// The menu's file for the display: `key=value` lines. Gauge rows are read from gauge.ini there.
    fn write_state(&self) {
        let (wanted, own) = (drive::WANTED.load(Relaxed), drive::OWN.load(Relaxed));
        let text = format!(
            "open={}\r\npage={}\r\nsel={}\r\nrows={}\r\ndrive={}\r\ncar={}\r\nmanual={}\r\nquickshift={}\r\nslide={}\r\nkits={}\r\nfree={}\r\nanycar={}\r\nheight={}\r\nwheelpos={}\r\ntyresize={}\r\nplace={}\r\nlang={}\r\nmenuplace={}\r\nmenusize={}\r\nmenudx={}\r\nmenudy={}\r\ngarage={}\r\ngaragear={}\r\n",
            u8::from(self.open),
            format!("{:?}", self.page).to_lowercase(),
            self.sel,
            self.rows().iter().map(|r| format!("{r:?}").to_lowercase()).collect::<Vec<_>>().join(","),
            // The car's own layout asked for is stock.
            if wanted == own { drive::STOCK } else { wanted },
            drive::name(own),
            u8::from(manual_gearbox::manual_on()),
            u8::from(self.quick_shift()),
            u8::from(manual_gearbox::balance::slide().unwrap_or(self.slide_aid())),
            u8::from(self.kits()),
            u8::from(self.free()),
            u8::from(self.any_car()),
            u8::from(self.height()),
            u8::from(self.wheel_pos()),
            u8::from(self.tyre_size()),
            self.gauge.place().map_or("custom", |i| PLACES[i]),
            self.lang(),
            MENU_PLACES[self.look.pick("place", &MENU_PLACES, 0)],
            self.look.percent("size", MENU_SIZE, 100),
            self.look.steps("dx"),
            self.look.steps("dy"),
            manual_gearbox::shop::status(),
            u8::from(self.garage_ar()),
        );
        let mut text = text;
        let titles = crate::cars::menu::titles();
        let opener = Opener::read(&self.look);
        text.push_str(&format!("openkey={}\r\nopenpad={}\r\n", opener.key_text(), opener.pad_text()));
        text.push_str(&manual_gearbox::balance::state());
        text.push_str(&format!("balsure={}\r\n", u8::from(self.sure)));
        if self.page == Page::BalName {
            text.push_str(&self.typed.state());
            text.push_str(&format!("namesaid={}\r\n", self.said));
        }
        let said = crate::cars::menu::said();
        let line = |t: &str| t.replace(['\r', '\n'], " ");
        text.push_str(&format!("carsaid={}\r\ncarabout={}\r\ncartitle={}\r\n", said.word, line(&said.about), line(&said.title)));
        text.push_str(&format!("carscount={}\r\ncarsready={}\r\n", titles.len(), u8::from(crate::cars::menu::ready())));
        if self.page == Page::Cars {
            // A window of the list round the chosen car; the display's rows are car0, car1 ... of that window.
            let n = titles.len();
            let sel = self.sel.min(n.saturating_sub(1));
            let first = sel.saturating_sub(CARS_SHOWN / 2).min(n.saturating_sub(CARS_SHOWN));
            let shown = &titles[first..n.min(first + CARS_SHOWN)];
            let clean = |t: &String| t.replace(['|', '\r', '\n'], " ");
            text = text
                .lines()
                .map(|l| {
                    if l.starts_with("sel=") {
                        format!("sel={}", sel - first)
                    } else if l.starts_with("rows=") {
                        format!("rows={}", (0..shown.len()).map(|i| format!("car{i}")).collect::<Vec<_>>().join(","))
                    } else {
                        l.to_string()
                    }
                })
                .collect::<Vec<_>>()
                .join("\r\n");
            text.push_str(&format!("\r\ncars={}\r\ncarsat={}\r\n", shown.iter().map(clean).collect::<Vec<_>>().join("|"), sel + 1));
        }
        let path = menu_file();
        let tmp = path.with_extension("tmp");
        if std::fs::write(&tmp, text).is_ok() {
            let _ = std::fs::rename(&tmp, &path);
        }
    }
}

// ---- A name typed ---------------------------------------------------------------------------------------
/// The letters on the page, a row a line, left to right as on a keyboard; the last row's words are the display's:
/// the other letters, a space, erase, save.
const ARABIC: [&str; 5] = ["1234567890-", "ضصثقفغعهخحج", "شسيبلاتنمكط", "ئءؤرىةوزظدذ", "أإآ"];
const LATIN: [&str; 5] = ["1234567890-", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM", "._+&#"];
const LAST_ROW: [&str; 4] = ["other", "space", "erase", "save"];

/// A name is being typed: every key is the page's (no lock elsewhere).
static NAMING: AtomicBool = AtomicBool::new(false);

struct Typed {
    name: String,
    /// The saved one's name is changed; else a new one is saved.
    again: bool,
    /// The name is one offered: the first letter typed takes its place.
    fresh: bool,
    /// The last key was an arrow: Enter presses the letter chosen.
    moved: bool,
    latin: bool,
    /// The letter chosen (column, row); at first "save".
    at: (usize, usize),
    model: u64,
}

impl Default for Typed {
    fn default() -> Self {
        Self { name: String::new(), again: false, fresh: false, moved: false, latin: false, at: (3, 5), model: 0 }
    }
}

enum Typing {
    Text(String),
    Erase,
    Enter,
    Move(Nav),
    Leave,
}

impl Typed {
    fn rows(&self) -> &'static [&'static str; 5] {
        if self.latin { &LATIN } else { &ARABIC }
    }

    fn count(&self, row: usize) -> usize {
        self.rows().get(row).map_or(LAST_ROW.len(), |r| r.chars().count())
    }

    /// The middle of a key, in letters' widths from the left (each row stands in the middle; the last is as wide as 11).
    fn middle(&self, col: usize, row: usize) -> f32 {
        let n = self.count(row) as f32;
        if row == 5 { 11.0 / n * (col as f32 + 0.5) } else { (11.0 - n) / 2.0 + col as f32 + 0.5 }
    }

    fn go(&mut self, x: i32, y: i32) {
        let (col, row) = self.at;
        if y == 0 {
            self.at.0 = cycle(col, self.count(row), x);
            return;
        }
        let (from, to) = (self.middle(col, row), cycle(row, 6, y));
        let near = (0..self.count(to)).min_by(|a, b| (self.middle(*a, to) - from).abs().total_cmp(&(self.middle(*b, to) - from).abs()));
        self.at = (near.unwrap_or(0), to);
    }

    fn add(&mut self, text: &str) {
        if std::mem::take(&mut self.fresh) {
            self.name.clear();
        }
        self.moved = false;
        for c in text.chars().filter(|c| !c.is_control()) {
            if self.name.chars().count() < manual_gearbox::balance::NAME_MOST && !(c == ' ' && self.name.is_empty()) {
                self.name.push(c);
            }
        }
    }

    fn erase(&mut self) {
        self.moved = false;
        if std::mem::take(&mut self.fresh) {
            self.name.clear();
        }
        self.name.pop();
    }

    /// The letter chosen is pressed. Whether it was "save".
    fn press(&mut self) -> bool {
        let (col, row) = self.at;
        let moved = self.moved;
        match (row, col) {
            (5, 0) => {
                self.latin = !self.latin;
            }
            (5, 1) => self.add(" "),
            (5, 2) => self.erase(),
            (5, _) => return true,
            _ => {
                if let Some(c) = self.rows()[row].chars().nth(col) {
                    self.add(&c.to_string());
                }
            }
        }
        self.moved = moved;
        false
    }

    fn state(&self) -> String {
        let letters = self.rows().map(|r| r.chars().map(String::from).collect::<Vec<_>>().join(" ")).join("|");
        format!("name={}\r\nnamespace={}\r\nnamefresh={}\r\nnameagain={}\r\nletters={letters}|{}\r\nletterx={}\r\nlettery={}\r\nlatin={}\r\n", self.name, u8::from(self.name.ends_with(' ')), u8::from(self.fresh), u8::from(self.again), LAST_ROW.join(" "), self.at.0, self.at.1, u8::from(self.latin))
    }
}

/// What a key writes in the language the game's window types in now ("" for none).
fn written_by(vk: i32, thread: u32) -> String {
    use windows_sys::Win32::UI::Input::KeyboardAndMouse::{GetAsyncKeyState, GetKeyState, GetKeyboardLayout, MapVirtualKeyExW, ToUnicodeEx};
    let mut keys = [0u8; 256];
    let mut out = [0u16; 8];
    // SAFETY: plain queries, and the call's own buffers with their lengths.
    let n = unsafe {
        let held = |k: i32| GetAsyncKeyState(k) as u16 & 0x8000 != 0;
        if held(0x11) || held(0x12) || held(0x5B) || held(0x5C) {
            return String::new();
        }
        keys[0x10] = if held(0x10) { 0x80 } else { 0 };
        keys[0x14] = (GetKeyState(0x14) & 1) as u8;
        let layout = GetKeyboardLayout(thread);
        // (4: the keyboard's own state is left as it is)
        ToUnicodeEx(vk as u32, MapVirtualKeyExW(vk as u32, 0, layout), keys.as_ptr(), out.as_mut_ptr(), out.len() as i32, 4, layout)
    };
    String::from_utf16_lossy(&out[..n.clamp(0, 8) as usize])
}

fn with_menu<T>(f: impl FnOnce(&mut Menu) -> T) -> T {
    let mut m = MENU.lock().unwrap_or_else(|e| e.into_inner());
    f(m.get_or_insert_with(Menu::new))
}

pub fn menu_file() -> PathBuf {
    crate::root().join("logs").join("manual6-menu.txt")
}

pub fn is_open() -> bool {
    OPEN.load(Relaxed)
}

// ---- The pad --------------------------------------------------------------------------------------------
/// The pad's buttons as the gearbox has them (larp's bits).
const A: u32 = 0x4;
const B: u32 = 0x8;
const UP: u32 = 0x40;
const DOWN: u32 = 0x80;
const LEFT: u32 = 0x100;
const RIGHT: u32 = 0x200;
const RB: u32 = 0x800;
/// Hidden from the game while the menu is open (and the buttons that open it).
const OURS: u32 = A | B | UP | DOWN | LEFT | RIGHT | RB;
/// The pad's buttons by their names in menu.ini.
const BUTTONS: [(&str, u32); 14] = [
    ("lb", 0x400),
    ("rb", RB),
    ("l3", 0x1000),
    ("r3", 0x2000),
    ("view", 0x2),
    ("menu", 0x1),
    ("a", A),
    ("b", B),
    ("x", 0x10),
    ("y", 0x20),
    ("up", UP),
    ("down", DOWN),
    ("left", LEFT),
    ("right", RIGHT),
];

// ---- What opens the menu --------------------------------------------------------------------------------
/// Ctrl, Shift, Alt held with the key.
const HOLDS: [(&str, i32, i32); 3] = [("ctrl", 1, 0x11), ("shift", 2, 0x10), ("alt", 4, 0x12)];
const HOME: i32 = 0x24;
/// R1 + Right. (R1 + Left opens other mods' menus.)
const COMBO: u32 = RB | RIGHT;

/// The key and the pad's buttons that open and close the menu. menu.ini: `openkey=24` (a virtual-key code in hex),
/// `openkey=ctrl+75`, `openpad=rb+right`; `off` for none. Should both be off, the key is Home: the menu always
/// opens some way.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
struct Opener {
    /// 0: none.
    key: i32,
    /// Of [`HOLDS`].
    holds: i32,
    pad: u32,
}

impl Opener {
    fn read(look: &Ini) -> Self {
        let (mut key, holds) = look.get("openkey").and_then(Self::key_of).unwrap_or((HOME, 0));
        let pad = look.get("openpad").and_then(Self::pad_of).unwrap_or(COMBO);
        if key == 0 && pad == 0 {
            key = HOME;
        }
        Self { key, holds: if key == 0 { 0 } else { holds }, pad }
    }

    /// `None`: not a key this menu can open with (the arrows and the like work it).
    fn key_of(text: &str) -> Option<(i32, i32)> {
        let text = text.to_ascii_lowercase();
        if text == "off" {
            return Some((0, 0));
        }
        let (mut key, mut holds) = (0, 0);
        for part in text.split('+').map(str::trim) {
            match HOLDS.iter().find(|h| h.0 == part) {
                Some(h) => holds |= h.1,
                None => key = i32::from_str_radix(part.trim_start_matches("0x"), 16).ok()?,
            }
        }
        // (from 7: the mouse's buttons are not keys)
        ((7..0xFF).contains(&key) && !KEYS.iter().any(|k| k.0 == key) && !HOLDS.iter().any(|h| h.2 == key)).then_some((key, holds))
    }

    /// `None`: not such buttons. One button alone would open it by accident all the time.
    fn pad_of(text: &str) -> Option<u32> {
        let text = text.to_ascii_lowercase();
        if text == "off" {
            return Some(0);
        }
        let bits = text.split('+').map(str::trim).try_fold(0, |all, part| BUTTONS.iter().find(|b| b.0 == part).map(|b| all | b.1))?;
        (bits.count_ones() >= 2).then_some(bits)
    }

    fn key_text(self) -> String {
        if self.key == 0 {
            return "off".into();
        }
        let mut text = String::new();
        for h in HOLDS.iter().filter(|h| self.holds & h.1 != 0) {
            text.push_str(h.0);
            text.push('+');
        }
        format!("{text}{:x}", self.key)
    }

    fn pad_text(self) -> String {
        let names: Vec<&str> = BUTTONS.iter().filter(|b| self.pad & b.1 != 0).map(|b| b.0).collect();
        if names.is_empty() { "off".into() } else { names.join("+") }
    }
}

/// The pad's buttons that open the menu, all together (0: none).
static OPEN_PAD: AtomicU32 = AtomicU32::new(COMBO);
static TOGGLE_HOLDS: AtomicI32 = AtomicI32::new(0);

fn set_opener(o: &Opener) {
    let (key, holds) = env_key().map_or((o.key, o.holds), |k| (k, 0));
    TOGGLE_KEY.store(key, Relaxed);
    TOGGLE_HOLDS.store(holds, Relaxed);
    if OPEN_PAD.swap(o.pad, Relaxed) != o.pad {
        tracing::info!(buttons = %o.pad_text(), "manual6: the pad's buttons that open the menu");
    }
}

/// `MANUAL6_MENU_KEY`, a virtual-key code.
fn env_key() -> Option<i32> {
    let v = std::env::var("MANUAL6_MENU_KEY").or_else(|_| std::env::var("MANUAL6_DRIVE_KEY")).ok()?;
    let v = v.trim();
    v.strip_prefix("0x").map_or_else(|| v.parse().ok(), |h| i32::from_str_radix(h, 16).ok())
}

/// The pad's buttons that open the menu (for the log).
pub fn open_pad() -> u32 {
    OPEN_PAD.load(Relaxed)
}

/// Held D-pad directions repeat after this, then this often.
const REPEAT_AFTER: Duration = Duration::from_millis(400);
const REPEAT_EVERY: Duration = Duration::from_millis(120);

struct PadState {
    last: u32,
    /// Since when each direction is held, and its last repeat.
    held: [Option<(Instant, Instant)>; 4],
    /// Buttons held when the menu closed: kept from the game until let go.
    swallow: u32,
    /// Buttons held when the menu opened: no navigation until let go.
    ignore: u32,
    /// When the pad's buttons last opened or closed it: a second press of it this soon is not taken (another mod's
    /// reading of the same pad can come between ours, without the buttons).
    toggled: Option<Instant>,
}

static PAD: Mutex<PadState> = Mutex::new(PadState { last: 0, held: [None; 4], swallow: 0, ignore: 0, toggled: None });
const TOGGLE_AGAIN: Duration = Duration::from_millis(400);

/// One pad reading: works the menu and returns the buttons the game must not get.
pub fn pad(bits: u32, now: Instant) -> u32 {
    let mut p = PAD.lock().unwrap_or_else(|e| e.into_inner());
    let pressed = bits & !p.last;
    p.last = bits;
    p.swallow &= bits;
    p.ignore &= bits;
    let mut navs = Vec::new();
    let combo = open_pad();
    let ours = OURS | combo;
    if combo != 0 && bits & combo == combo && pressed & combo != 0 {
        if p.toggled.is_none_or(|t| now.duration_since(t) >= TOGGLE_AGAIN) {
            navs.push(Nav::Toggle);
            p.toggled = Some(now);
        }
        p.ignore = bits;
        p.held = [None; 4];
    } else if is_open() {
        let (bits, pressed) = (bits & !p.ignore, pressed & !p.ignore);
        for (i, (bit, nav)) in [(UP, Nav::Up), (DOWN, Nav::Down), (LEFT, Nav::Left), (RIGHT, Nav::Right)].into_iter().enumerate() {
            if pressed & bit != 0 {
                p.held[i] = Some((now, now));
                navs.push(nav);
            } else if bits & bit == 0 {
                p.held[i] = None;
            } else if let Some((since, last)) = p.held[i]
                && now.duration_since(since) >= REPEAT_AFTER
                && now.duration_since(last) >= REPEAT_EVERY
            {
                p.held[i] = Some((since, now));
                navs.push(nav);
            }
        }
        if pressed & A != 0 {
            navs.push(Nav::Ok);
        }
        if pressed & B != 0 {
            navs.push(Nav::Back);
        }
    } else {
        p.held = [None; 4];
    }
    if !navs.is_empty() {
        let open = with_menu(|m| {
            for nav in navs {
                m.press(nav);
            }
            m.open
        });
        if !open {
            p.swallow = bits & ours;
        }
    }
    if is_open() { ours | p.swallow } else { p.swallow }
}

// ---- Keys kept from the game ----------------------------------------------------------------------------
/// The menu's keys: the one that opens it, then VK_UP, VK_DOWN, VK_LEFT, VK_RIGHT, VK_RETURN, VK_ESCAPE, VK_BACK.
static TOGGLE_KEY: AtomicI32 = AtomicI32::new(HOME);
const KEYS: [(i32, Nav); 7] =
    [(0x26, Nav::Up), (0x28, Nav::Down), (0x25, Nav::Left), (0x27, Nav::Right), (0x0D, Nav::Ok), (0x1B, Nav::Back), (0x08, Nav::Back)];
/// Menu keys still held since it was open (bit i: `KEYS[i]`).
static KEYS_HELD: AtomicU32 = AtomicU32::new(0);

/// Whether those of Ctrl, Shift and Alt are held.
fn holds_down(holds: i32) -> bool {
    use windows_sys::Win32::UI::Input::KeyboardAndMouse::GetAsyncKeyState;
    // SAFETY: a plain query.
    HOLDS.iter().filter(|h| holds & h.1 != 0).all(|h| unsafe { GetAsyncKeyState(h.2) } as u16 & 0x8000 != 0)
}

/// Whether larp must read this key as up: the menu's key always, the others while the menu is open or
/// since, while still held.
pub fn hides_key(vk: i32) -> bool {
    if vk >= 8 && NAMING.load(Relaxed) {
        return true;
    }
    if vk != 0 && vk == TOGGLE_KEY.load(Relaxed) {
        // (with Ctrl, Shift or Alt asked for: the key alone is the game's)
        return holds_down(TOGGLE_HOLDS.load(Relaxed));
    }
    KEYS.iter().position(|&(k, _)| k == vk).is_some_and(|i| is_open() || KEYS_HELD.load(Relaxed) & (1 << i) != 0)
}

// ---- The keyboard, and the files ------------------------------------------------------------------------
/// Polls the keyboard while the game's window is in front, and writes what changed.
pub fn start() {
    use windows_sys::Win32::UI::Input::KeyboardAndMouse::GetAsyncKeyState;
    use windows_sys::Win32::UI::WindowsAndMessaging::{GetForegroundWindow, GetWindowThreadProcessId};
    // menu.ini's settings for the mod from the start, before the menu is ever opened.
    with_menu(|m| {
        let o = Opener::read(&m.look);
        tracing::info!(key = %o.key_text(), pad = %o.pad_text(), "manual6: what opens the menu");
    });
    let keys = KEYS;
    let _ = std::thread::Builder::new().name("manual6-menu".into()).spawn(move || {
        with_menu(|m| m.write_state());
        let mut was_toggle = false;
        let mut looked = Instant::now();
        let mut height_line = String::new();
        let mut held: [Option<(Instant, Instant)>; 7] = [None; 7];
        // The keys down while a name is typed, and when Backspace or an arrow may count again.
        let mut typing: Option<[bool; 256]> = None;
        let mut again = Instant::now();
        loop {
            // (sooner while a name is typed, for quick fingers)
            std::thread::sleep(Duration::from_millis(if NAMING.load(Relaxed) { 10 } else { 30 }));
            #[cfg(feature = "garage-test")]
            manual_gearbox::garage::install();
            // The garage menu's hooks (they learn from the first real visit).
            #[cfg(not(feature = "garage-test"))]
            manual_gearbox::shop::install();
            // Every style's options in any garage, and the drift setup.
            manual_gearbox::kits::install();
            // Nothing to pay in a garage (when its switch is on).
            manual_gearbox::free::install();
            // A livery of the user's over the car's own paint.
            manual_gearbox::livery::install();
            // Ride height from the garage's list.
            manual_gearbox::susp::install();
            manual_gearbox::balance::install();
            manual_gearbox::balance::flush();
            let now = Instant::now();
            // SAFETY: plain queries.
            let (front, thread) = unsafe {
                let mut pid = 0;
                let thread = GetWindowThreadProcessId(GetForegroundWindow(), &mut pid);
                (pid == std::process::id(), thread)
            };
            // Our own import: larp's is ours (`key_state` in lib.rs) and reads these keys as up.
            let raw = |k: i32| unsafe { GetAsyncKeyState(k) } as u16 & 0x8000 != 0;
            let down = |k: i32| front && raw(k);
            // While open, the keys held now stay hidden after it closes, until let go.
            let held_now = keys.iter().enumerate().filter(|&(_, &(k, _))| raw(k)).fold(0u32, |all, (i, _)| all | 1 << i);
            if is_open() {
                KEYS_HELD.store(held_now, Relaxed);
            } else {
                KEYS_HELD.fetch_and(held_now, Relaxed);
            }
            // The ride height's entries in the garage: up, down, Enter or Shift (set), and the keys that leave them.
            if !is_open() {
                manual_gearbox::susp::keys(down(0x26), down(0x28), down(0x0D) || down(0x10), down(0x52) || down(0x1B) || down(0x08));
            }
            let height = manual_gearbox::susp::state_line();
            if height != height_line {
                let path = crate::root().join("logs").join("manual6-height.txt");
                let tmp = path.with_extension("tmp");
                if std::fs::write(&tmp, &height).is_ok() && std::fs::rename(&tmp, &path).is_ok() {
                    height_line = height;
                }
            }
            let mut navs = Vec::new();
            let mut typed = Vec::new();
            if NAMING.load(Relaxed) {
                // (those already down as the page opens are not typed)
                let was = typing.get_or_insert_with(|| std::array::from_fn(|k| raw(k as i32)));
                for vk in 8..255 {
                    let is = down(vk);
                    let first = is && !was[vk as usize];
                    let repeats = is && !first && matches!(vk, 0x08 | 0x25..=0x28) && now >= again;
                    was[vk as usize] = is;
                    if !first && !repeats {
                        continue;
                    }
                    again = if first { now + REPEAT_AFTER } else { now + REPEAT_EVERY / 2 };
                    match KEYS.iter().find(|k| k.0 == vk) {
                        Some((_, nav @ (Nav::Up | Nav::Down | Nav::Left | Nav::Right))) => typed.push(Typing::Move(*nav)),
                        Some((_, Nav::Ok)) => typed.push(Typing::Enter),
                        Some((0x08, _)) => typed.push(Typing::Erase),
                        Some(_) => typed.push(Typing::Leave),
                        None => {
                            let text = written_by(vk, thread);
                            if text.chars().any(|c| !c.is_control()) {
                                typed.push(Typing::Text(text));
                            }
                        }
                    }
                }
            } else {
                typing = None;
            }
            let on_name = typing.is_some();
            let toggle = TOGGLE_KEY.load(Relaxed);
            let t = toggle != 0 && down(toggle) && holds_down(TOGGLE_HOLDS.load(Relaxed));
            if t && !was_toggle && !on_name {
                navs.push(Nav::Toggle);
            }
            was_toggle = t;
            for (i, &(k, nav)) in keys.iter().enumerate() {
                if !down(k) {
                    held[i] = None;
                    continue;
                }
                let repeats = matches!(nav, Nav::Up | Nav::Down | Nav::Left | Nav::Right);
                if on_name {
                    // (and what is still held when the page goes is not a press on the next)
                    held[i] = Some((now, now));
                    continue;
                }
                match held[i] {
                    None => {
                        held[i] = Some((now, now));
                        navs.push(nav);
                    }
                    Some((since, last)) if repeats && now.duration_since(since) >= REPEAT_AFTER && now.duration_since(last) >= REPEAT_EVERY => {
                        held[i] = Some((since, now));
                        navs.push(nav);
                    }
                    Some(_) => {}
                }
            }
            with_menu(|m| {
                for nav in navs {
                    m.press(nav);
                }
                for k in typed {
                    if m.open && m.page == Page::BalName {
                        m.key(k);
                    }
                }
                m.tick();
                if now.duration_since(looked) >= Duration::from_millis(700) {
                    looked = now;
                    m.reread();
                }
                if m.gauge_dirty {
                    m.gauge_dirty = false;
                    m.gauge.save();
                }
                if m.look_dirty {
                    m.look_dirty = false;
                    m.save_look();
                }
                // While open, the car's layout and the gearbox may change from elsewhere: kept fresh.
                if m.state_dirty || m.open {
                    m.state_dirty = false;
                    m.write_state();
                }
            });
        }
    });
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The tests that open and close a menu share its flag (OPEN): one at a time.
    fn turn() -> std::sync::MutexGuard<'static, ()> {
        static TURN: std::sync::Mutex<()> = std::sync::Mutex::new(());
        TURN.lock().unwrap_or_else(|e| e.into_inner())
    }

    fn gauge(text: &str) -> Ini {
        Ini { name: "gauge.ini", lines: text.lines().map(str::to_owned).collect() }
    }

    fn menu(open: bool, page: Page, g: &str) -> Menu {
        let mut m = Menu::with(gauge(g), Ini { name: "menu.ini", lines: vec!["lang=ar".into()] });
        (m.open, m.page, m.state_dirty) = (open, page, false);
        m
    }

    #[test]
    fn a_name_is_typed_with_letters_and_keys() {
        let mut t = Typed { name: "وزنية 1".into(), fresh: true, ..Typed::default() };
        // The name offered is saved as it is, or gives way to the first letter.
        assert!(t.press() && t.name == "وزنية 1");
        t.add("در");
        t.add("فت");
        assert_eq!(t.name, "درفت");
        t.erase();
        t.add(" \r");
        assert_eq!(t.name, "درف ");
        t.add(&"x".repeat(99));
        assert_eq!(t.name.chars().count(), manual_gearbox::balance::NAME_MOST);
        // Every letter can be reached and is one of the row's, in either language.
        for latin in [false, true] {
            t.latin = latin;
            for row in 0..6 {
                for col in 0..t.count(row) {
                    for (x, y) in [(1, 0), (-1, 0), (0, 1), (0, -1)] {
                        t.at = (col, row);
                        t.go(x, y);
                        assert!(t.at.1 < 6 && t.at.0 < t.count(t.at.1));
                    }
                }
            }
        }
        t.at = (0, 1);
        (t.name, t.fresh) = (String::new(), false);
        assert!(!t.press() && t.name == "Q");
        t.at = (0, 5);
        assert!(!t.press() && !t.latin);
        assert_eq!(t.state().lines().find(|l| l.starts_with("letters=")).unwrap().split('|').count(), 6);
    }

    #[test]
    fn gauge_ini_keeps_what_it_does_not_know() {
        let _turn = turn();
        let mut g = gauge("; a comment\nstyle=round\nx=0.3\ny=0.4\nsize=1.2\nopacity=0.7");
        assert_eq!(g.pick("style", &STYLES, 0), 1);
        assert_eq!(g.percent("size", SIZE, 100), 120);
        assert_eq!(g.percent("opacity", OPACITY, 100), 70);
        assert_eq!(g.place(), None, "an old file with a dragged place");
        g.set("place", "tl");
        g.set("style", "sport");
        assert_eq!(g.lines, ["; a comment", "style=sport", "x=0.3", "y=0.4", "size=1.2", "opacity=0.7", "place=tl"]);
        assert_eq!(g.place(), Some(3));
        assert_eq!(gauge("x=-1\ny=-1").place(), Some(0));
    }

    #[test]
    fn rows_change_and_stop_at_their_ends() {
        let _turn = turn();
        let mut m = menu(true, Page::Gauge, "size=1.5\nopacity=0.3\nstyle=minimal");
        m.change(Row::Size, 1, false);
        m.change(Row::Size, 1, false);
        assert_eq!(m.gauge.get("size"), Some("1.6"));
        m.change(Row::Size, 1, true);
        assert_eq!(m.gauge.get("size"), Some("0.5"), "Enter starts again past the end");
        m.change(Row::Opacity, -1, false);
        assert_eq!(m.gauge.get("opacity"), Some("0.3"));
        m.change(Row::Style, 1, false);
        assert_eq!(m.gauge.get("style"), Some("dual"));
        m.change(Row::Show, 1, true);
        assert_eq!(m.gauge.get("show"), Some("0"));
        m.change(Row::GaugeX, 1, false);
        m.change(Row::GaugeY, -1, false);
        assert_eq!((m.gauge.get("dx"), m.gauge.get("dy")), (Some("1"), Some("-1")));
        m.change(Row::Place, -1, false);
        assert_eq!(m.gauge.get("place"), Some("tc"));
        assert_eq!(m.gauge.get("dx"), Some("0"), "a new place starts without moves");
        for _ in 0..200 {
            m.change(Row::GaugeY, 1, false);
        }
        assert_eq!(m.gauge.get("dy"), Some("80"));
        assert!(m.gauge_dirty);
    }

    #[test]
    fn the_pads_buttons_open_and_close_and_keep_their_buttons() {
        let _turn = turn();
        // Another test may have left the shared flag open (its menu's press sets it).
        OPEN.store(false, Relaxed);
        // (a menu of the test's own: the user's menu.ini may say other buttons)
        *MENU.lock().unwrap_or_else(|e| e.into_inner()) = Some(menu(false, Page::Main, ""));
        set_opener(&Opener { key: HOME, holds: 0, pad: COMBO });
        let t = Instant::now();
        let at = |ms| t + Duration::from_millis(ms);
        assert_eq!(pad(RB, at(0)), 0, "R1 alone reaches the game");
        assert_eq!(pad(RB | LEFT, at(5)), 0, "R1 + Left is another mod's");
        pad(RB, at(8));
        assert_eq!(pad(RB | RIGHT, at(10)) & (RB | RIGHT), RB | RIGHT, "the combo opens it");
        assert!(is_open());
        // Right still held: no change before it is let go, even past the repeat.
        assert_eq!(pad(RB | RIGHT, at(900)) & UP, UP, "the D-pad is hidden while open");
        assert_eq!(with_menu(|m| m.sel), 0);
        pad(0, at(950));
        pad(DOWN, at(1000));
        assert_eq!(with_menu(|m| m.sel), 1);
        pad(0, at(1050));
        assert_eq!(pad(B, at(1100)), B, "B closes, and is kept from the game");
        assert!(!is_open());
        assert_eq!(pad(B, at(1150)), B, "still held");
        assert_eq!(pad(0, at(1200)), 0);
        assert_eq!(pad(UP, at(1250)), 0, "closed: the D-pad is the game's");
        assert!(hides_key(0x24) && !hides_key(0x26));
        // Other buttons, then none.
        set_opener(&Opener { key: 0x75, holds: 0, pad: 0x3000 });
        assert!(!hides_key(0x24) && hides_key(0x75));
        assert_eq!(pad(RB | RIGHT, at(2000)), 0);
        assert_eq!(pad(0x3000, at(2100)) & 0x3000, 0x3000);
        assert!(is_open());
        pad(0, at(2200));
        pad(0x3000, at(3000));
        assert!(!is_open());
        set_opener(&Opener { key: HOME, holds: 0, pad: 0 });
        pad(0, at(3100));
        assert_eq!(pad(0xFFFF, at(4000)), 0, "no buttons chosen: nothing opens it");
        assert!(!is_open());
        set_opener(&Opener { key: HOME, holds: 0, pad: COMBO });
    }

    #[test]
    fn what_opens_the_menu_is_read_from_menu_ini() {
        let read = |t: &str| {
            let o = Opener::read(&Ini { name: "menu.ini", lines: t.lines().map(str::to_owned).collect() });
            (o.key_text(), o.pad_text())
        };
        let is = |t: &str, k: &str, p: &str| assert_eq!(read(t), (k.to_string(), p.to_string()), "{t}");
        is("", "24", "rb+right");
        is("openkey=75\nopenpad=l3+r3", "75", "l3+r3");
        is("openkey=Ctrl+Shift+4D\nopenpad=LB+Up", "ctrl+shift+4d", "lb+up");
        is("openkey=off", "off", "rb+right");
        is("openpad=off", "24", "off");
        is("openkey=off\nopenpad=off", "24", "off");
        // the keys that work the menu, one button alone, and nonsense: the usual ones
        is("openkey=26\nopenpad=rb", "24", "rb+right");
        is("openkey=zz\nopenpad=foo+rb", "24", "rb+right");
    }

    #[test]
    fn the_cars_own_layout_is_not_offered() {
        let _turn = turn();
        use drive::{ALL, FRONT, REAR, STOCK, step};
        assert_eq!(step(STOCK, 1, REAR), ALL);
        assert_eq!(step(ALL, 1, REAR), FRONT);
        assert_eq!(step(FRONT, 1, REAR), STOCK);
        assert_eq!(step(STOCK, -1, FRONT), REAR);
        assert_eq!(step(REAR, 1, REAR), ALL, "the car's own, asked before, counts as stock");
        assert_eq!(step(FRONT, 1, STOCK), STOCK, "a car not seen yet: all four");
    }

    #[test]
    fn the_selection_wraps_and_the_gauge_has_its_page() {
        let _turn = turn();
        let mut m = menu(false, Page::Main, "");
        m.press(Nav::Down);
        assert_eq!(m.sel, 0, "closed: nothing moves");
        m.press(Nav::Toggle);
        m.press(Nav::Up);
        assert_eq!(m.sel, MAIN.len() - 1);
        assert_eq!(MAIN[m.sel], Row::MenuLang, "the language is the last row of the main page");
        m.press(Nav::Ok);
        assert_eq!(m.lang(), "en");
        m.press(Nav::Left);
        assert_eq!(m.lang(), "ar");
        m.press(Nav::Up);
        assert_eq!(MAIN[m.sel], Row::Menu);
        m.press(Nav::Up);
        assert_eq!(MAIN[m.sel], Row::Gauge);
        m.press(Nav::Left);
        assert_eq!(m.page, Page::Main, "Left does not open it");
        m.press(Nav::Ok);
        assert!(m.page == Page::Gauge && m.sel == 0);
        m.press(Nav::Up);
        assert_eq!(m.sel, GAUGE.len() - 1);
        m.press(Nav::Back);
        assert!(m.open && m.page == Page::Main, "Back from the gauge's page: the main one");
        assert_eq!(MAIN[m.sel], Row::Gauge);
        m.press(Nav::Back);
        assert!(!m.open);
        m.page = Page::Gauge;
        m.press(Nav::Toggle);
        assert!(m.open && m.page == Page::Main, "opens on the main page");
        // The menu's page: size, place, moves.
        m.press(Nav::Up);
        m.press(Nav::Up);
        assert_eq!(MAIN[m.sel], Row::Menu);
        m.press(Nav::Right);
        assert_eq!(m.page, Page::Menu);
        m.press(Nav::Right);
        assert_eq!(m.look.get("size"), Some("1.1"));
        m.press(Nav::Down);
        m.press(Nav::Left);
        assert_eq!(m.look.get("place"), Some("right"));
        m.press(Nav::Down);
        m.press(Nav::Left);
        m.press(Nav::Left);
        assert_eq!(m.look.get("dx"), Some("-2"));
        m.press(Nav::Down);
        m.press(Nav::Right);
        assert_eq!(m.look.get("dy"), Some("1"));
        m.press(Nav::Ok);
        assert_eq!(m.look.get("dy"), Some("0"), "Enter / A: back to 0");
        assert!(m.look_dirty && !m.gauge_dirty);
        m.press(Nav::Back);
        assert_eq!(MAIN[m.sel], Row::Menu);
    }
}
