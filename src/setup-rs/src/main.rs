//! Xbox Ally X: one file to install it.
//!
//! The exe carries the package, the Windows framework packages it needs and the certificate. Its
//! manifest asks Windows for administrator, so the person installing sees one permission prompt and
//! no script runs at all. Everything below is plain Win32 and WinRT: no runtime to install, no
//! PowerShell, nothing for a policy to block.
//!
//! `--quiet` does the same work with no windows and an exit code, which is how CI tests it.

#![windows_subsystem = "windows"]

use std::ffi::OsStr;
use std::os::windows::ffi::OsStrExt;
use std::path::{Path, PathBuf};
use windows::core::HSTRING;
use windows::Foundation::Uri;
use windows::Management::Deployment::{DeploymentOptions, PackageManager};

mod payload {
    include!(concat!(env!("OUT_DIR"), "/payload.rs"));
}

#[link(name = "user32")]
extern "system" {
    fn MessageBoxW(hwnd: *mut core::ffi::c_void, text: *const u16, caption: *const u16, kind: u32) -> i32;
}

const APP: &str = "Xbox Ally X";

fn main() {
    let quiet = std::env::args().any(|a| a == "--quiet");
    let result = run(quiet);

    match result {
        Ok(message) => {
            if !quiet {
                say(&message, APP);
            }
        }
        Err(message) => {
            if !quiet {
                say(&message, "Xbox Ally X: install failed");
            }
            std::process::exit(1);
        }
    }
}

fn run(quiet: bool) -> Result<String, String> {
    let folder = extract()?;
    step(quiet, &format!("Unpacked into {}", folder.display()));

    let msix = newest(&folder, "msix")?;
    let cer = newest(&folder, "cer")?;
    let appx = all(&folder, "appx");

    step(quiet, "Trusting the certificate...");
    trust(&cer)?;

    step(quiet, "Adding the Windows pieces the app needs...");
    for file in &appx {
        match add(file) {
            Ok(()) => step(quiet, &format!("  added {}", name(file))),
            Err(message) => step(quiet, &format!("  skipped {}: {}", name(file), message)),
        }
    }

    step(quiet, "Installing Xbox Ally X...");
    match add(&msix) {
        Ok(()) => Ok("Xbox Ally X is installed.\n\nOpen Xbox Game Bar, open the widgets list, and pick \"Xbox Ally X\".\n\nTo remove it later: Settings > Apps > Installed apps > Xbox Ally X > Uninstall.".to_string()),
        Err(message) if message.contains("already installed") => Ok(message),
        Err(message) => Err(message),
    }
}

/// Unpacks what the exe carries into a folder of its own under %TEMP%.
fn extract() -> Result<PathBuf, String> {
    let folder = std::env::temp_dir().join(format!("xax-setup-{}", std::process::id()));
    std::fs::create_dir_all(&folder).map_err(|e| format!("Could not create {}: {}", folder.display(), e))?;

    for (name, bytes) in payload::FILES {
        let path = folder.join(name);
        std::fs::write(&path, bytes).map_err(|e| format!("Could not write {}: {}", path.display(), e))?;
    }

    if payload::FILES.is_empty() {
        return Err("This file carries no package, so it cannot install. Download it again.".to_string());
    }
    Ok(folder)
}

/// The certificate goes into the machine's Trusted People store, which is what sideloading needs.
fn trust(cer: &Path) -> Result<(), String> {
    let output = std::process::Command::new("certutil")
        .arg("-addstore")
        .arg("-f")
        .arg("TrustedPeople")
        .arg(cer)
        .output()
        .map_err(|e| format!("Could not run certutil: {}", e))?;

    if output.status.success() {
        return Ok(());
    }
    let text = String::from_utf8_lossy(&output.stdout).to_string() + &String::from_utf8_lossy(&output.stderr);
    Err(format!(
        "Windows would not trust the certificate: {}. Run this setup again, and if it keeps failing the file was changed after it was built.",
        first_line(&text)
    ))
}

/// Adds one package. ForceApplicationShutdown is what gets past Armoury Crate or Command Center
/// holding a framework package: Windows closes it instead of refusing.
fn add(path: &Path) -> Result<(), String> {
    let manager = PackageManager::new().map_err(|e| format!("Windows would not start its installer: {}", e))?;
    let uri = Uri::CreateUri(&HSTRING::from(path.to_string_lossy().to_string()))
        .map_err(|e| format!("Bad path {}: {}", path.display(), e))?;

    let operation = manager
        .AddPackageAsync(&uri, None, DeploymentOptions::ForceApplicationShutdown)
        .map_err(|e| explain(e.code().0 as u32, &e))?;

    operation.get().map(|_| ()).map_err(|e| explain(e.code().0 as u32, &e))
}

fn explain(code: u32, error: &windows::core::Error) -> String {
    match code {
        0x8007_3D02 => format!(
            "another app is using one of the files, so Windows would not replace it. Windows named it: {}. Close it, or let this setup close it by running again, and the install will finish.",
            error.message()
        ),
        0x8007_3D06 | 0x8007_3CFB => "a newer version of Xbox Ally X is already installed, so there is nothing to do.".to_string(),
        0x800B_0109 | 0x800B_0100 => "Windows does not trust the certificate yet. Run the setup again and choose Yes on the prompt.".to_string(),
        0x8007_3CF3 => format!(
            "a Windows piece this app needs could not be installed. Close Armoury Crate and Command Center, then run this setup again. Windows said: {}",
            error.message()
        ),
        _ => format!("Windows refused the install (0x{:08X}): {}", code, error.message()),
    }
}

fn newest(folder: &Path, extension: &str) -> Result<PathBuf, String> {
    let mut found = all(folder, extension);
    found.sort();
    found
        .pop()
        .ok_or_else(|| format!("This file is missing its .{} payload, so it cannot install. Download it again.", extension))
}

fn all(folder: &Path, extension: &str) -> Vec<PathBuf> {
    let mut found = Vec::new();
    if let Ok(list) = std::fs::read_dir(folder) {
        for entry in list.flatten() {
            let path = entry.path();
            if !path.is_file() {
                continue;
            }
            let name = path.file_name().unwrap_or_default().to_string_lossy().to_lowercase();
            if name.ends_with(&format!(".{}", extension)) && !name.contains("arm") {
                found.push(path);
            }
        }
    }
    found
}

fn name(path: &Path) -> String {
    path.file_name().unwrap_or_default().to_string_lossy().to_string()
}

fn first_line(text: &str) -> String {
    text.lines()
        .map(str::trim)
        .find(|line| !line.is_empty())
        .unwrap_or("no detail from Windows")
        .to_string()
}

fn step(quiet: bool, text: &str) {
    if !quiet {
        // A windowed program has no console, so the progress lines are only for --quiet runs.
        println!("{}", text);
    }
}

fn say(text: &str, caption: &str) {
    let body = wide(text);
    let title = wide(caption);
    // 0x40 = information icon, 0x30 = warning. Keep it on screen until they dismiss it.
    let kind = if caption.contains("failed") { 0x30 } else { 0x40 };
    unsafe {
        MessageBoxW(std::ptr::null_mut(), body.as_ptr(), title.as_ptr(), kind);
    }
}

fn wide(text: &str) -> Vec<u16> {
    OsStr::new(text).encode_wide().chain(std::iter::once(0)).collect()
}
