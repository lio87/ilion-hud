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

    // Elevation comes from the manifest, not from a script: Windows shows the prompt itself.
    if let Ok(manifest) = fs::canonicalize("app.manifest") {
        println!("cargo:rustc-link-arg=/MANIFEST:EMBED");
        println!("cargo:rustc-link-arg=/MANIFESTINPUT:{}", manifest.to_string_lossy());
    }
}
