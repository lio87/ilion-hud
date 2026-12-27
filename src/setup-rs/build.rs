// Puts the payload (package, framework packages, certificate) inside the exe, and embeds the
// manifest that makes Windows ask for administrator before anything runs.
use std::fs;
use std::path::Path;

fn main() {
    let payload = std::env::var("PAYLOAD_DIR").unwrap_or_else(|_| "payload".to_string());
    let out = std::env::var("OUT_DIR").expect("OUT_DIR");

    let mut entries: Vec<String> = Vec::new();
    if let Ok(list) = fs::read_dir(&payload) {
        for entry in list.flatten() {
            let path = entry.path();
            if !path.is_file() {
                continue;
            }
            let name = path.file_name().unwrap().to_string_lossy().to_string();
            let absolute = Path::new(&path).to_string_lossy().to_string();
            entries.push(format!("({:?}, include_bytes!({:?}) as &[u8])", name, absolute));
        }
    }
    entries.sort();
    if entries.is_empty() {
        println!("cargo:warning=no payload files found in {}", payload);
    }
    fs::write(
        Path::new(&out).join("payload.rs"),
        format!("pub static FILES: &[(&str, &[u8])] = &[{}];", entries.join(",")),
    )
    .expect("write payload.rs");
    println!("cargo:rerun-if-changed={}", payload);

    // Elevation comes from the linker's own UAC entry, not from a hand-written manifest: embedding
    // a manifest that declares its own assemblyIdentity collides with the one the linker generates
    // (mt.exe c1010001), and /MANIFESTUAC asks for administrator without that fight.
    println!("cargo:rustc-link-arg=/MANIFESTUAC:level='requireAdministrator'");
    println!("cargo:rustc-link-arg=/MANIFESTUAC:uiAccess='false'");
}
