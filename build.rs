//! Puts the mod's name, maker and version into CarsVIMod.dll (what Windows shows on the file's Details page), with
//! the resource compiler of the Windows SDK, which the linker needs anyway. Without it the dll is built all the same.

use std::path::{Path, PathBuf};

/// The newest `rc.exe` of the Windows SDK.
fn compiler() -> Option<PathBuf> {
    let programs = std::env::var_os("ProgramFiles(x86)")?;
    let bin = Path::new(&programs).join("Windows Kits").join("10").join("bin");
    let mut found: Vec<PathBuf> = std::fs::read_dir(bin)
        .ok()?
        .flatten()
        .map(|d| d.path().join("x64").join("rc.exe"))
        .filter(|p| p.is_file())
        .collect();
    found.sort();
    found.pop()
}

fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    println!("cargo:rerun-if-env-changed=CARGO_PKG_VERSION");
    let version = std::env::var("CARGO_PKG_VERSION").unwrap();
    let numbers = format!("{},0", version.replace('.', ","));
    let text = format!(
        r#"1 VERSIONINFO
FILEVERSION {numbers}
PRODUCTVERSION {numbers}
FILEOS 0x40004
FILETYPE 0x2
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904B0"
    BEGIN
      VALUE "CompanyName", "Lqpv"
      VALUE "FileDescription", "CarsVIMod: manual gearbox, garage and your own cars in the game"
      VALUE "FileVersion", "{version}"
      VALUE "InternalName", "CarsVIMod"
      VALUE "LegalCopyright", "Copyright (c) 2026 Lqpv"
      VALUE "OriginalFilename", "CarsVIMod.dll"
      VALUE "ProductName", "CarsVIMod"
      VALUE "ProductVersion", "{version}"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x409, 1200
  END
END
"#
    );
    let out = PathBuf::from(std::env::var_os("OUT_DIR").unwrap());
    let (source, result) = (out.join("version.rc"), out.join("version.res"));
    std::fs::write(&source, text).unwrap();
    let made = compiler().is_some_and(|rc| {
        std::process::Command::new(rc).arg("/nologo").arg("/fo").arg(&result).arg(&source).status().is_ok_and(|s| s.success())
    });
    if made {
        println!("cargo:rustc-cdylib-link-arg={}", result.display());
    } else {
        println!("cargo:warning=no Windows SDK resource compiler: the dll has no version information");
    }
}
