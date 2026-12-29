//! The Rust half of the Xbox Ally X host, first slice.
//!
//! This process speaks the same folder-bridge protocol the C# host speaks: the widget writes
//! `req-<id>.json` into the bridge folder and waits for `res-<id>.json`. The protocol needs
//! nothing from Windows but the file system, which is why it is the first piece ported: it can be
//! built and tested on any machine, and the widget cannot tell which language answered.
//!
//! What it does today: `ping`, and an honest refusal for every other command. What it does not do
//! yet: the backend (status, install, settings, XAX Mode), the heartbeat the widget reads to tell a
//! dead host from a slow command, and the app-service transport. See README.md.

use std::collections::BTreeMap;
use std::fs;
use std::io;
use std::path::{Path, PathBuf};
use std::thread::sleep;
use std::time::Duration;

/// The contract version the widget refuses to talk under. Mirrors IlionHud.Contract.Protocol.Version.
const PROTOCOL_VERSION: u32 = 2;

fn main() {
    let args: Vec<String> = std::env::args().skip(1).collect();

    if args.iter().any(|a| a == "--selftest") {
        match selftest() {
            Ok(()) => {
                println!("host selftest ok");
                std::process::exit(0);
            }
            Err(message) => {
                eprintln!("host selftest failed: {message}");
                std::process::exit(1);
            }
        }
    }

    let shared = match value_of(&args, "--bridge").map(PathBuf::from).or_else(default_folder) {
        Some(path) => path,
        None => {
            eprintln!("no package folder to bridge through");
            std::process::exit(3);
        }
    };

    match run_bridge(&shared) {
        Ok(()) => std::process::exit(0),
        Err(error) => {
            eprintln!("folder bridge: {error}");
            std::process::exit(2);
        }
    }
}

fn value_of(args: &[String], flag: &str) -> Option<String> {
    let mut it = args.iter();
    while let Some(arg) = it.next() {
        if arg == flag {
            return it.next().cloned();
        }
    }
    None
}

/// `%LOCALAPPDATA%\Packages\IlionHud_*\LocalState`, the folder the widget can also read.
fn default_folder() -> Option<PathBuf> {
    let local = std::env::var_os("LOCALAPPDATA")?;
    let packages = PathBuf::from(local).join("Packages");
    for entry in fs::read_dir(&packages).ok()? {
        let entry = entry.ok()?;
        let name = entry.file_name();
        let name = name.to_string_lossy();
        if name.starts_with("IlionHud_") {
            let state = entry.path().join("LocalState");
            if state.is_dir() {
                return Some(state);
            }
        }
    }
    None
}

fn run_bridge(shared: &Path) -> io::Result<()> {
    let folder = shared.join("bridge");
    fs::create_dir_all(&folder)?;
    fs::write(shared.join("host.ready"), format!("rs pid {}", std::process::id()))?;
    start_heartbeat(shared.join("host.alive"));
    println!("folder bridge ready at {}", folder.display());

    loop {
        if let Err(error) = serve_once(&folder) {
            eprintln!("folder bridge: {error}");
        }
        sleep(Duration::from_millis(200));
    }
}

/// Answers every request waiting in the folder. Returns how many were answered.
fn serve_once(folder: &Path) -> io::Result<usize> {
    let mut answered = 0;
    let mut requests: Vec<PathBuf> = Vec::new();
    for entry in fs::read_dir(folder)? {
        let path = entry?.path();
        let name = match path.file_name().and_then(|n| n.to_str()) {
            Some(name) => name.to_string(),
            None => continue,
        };
        if name.starts_with("req-") && name.ends_with(".json") {
            requests.push(path);
        }
    }
    requests.sort();

    for request in requests {
        let name = match request.file_name().and_then(|n| n.to_str()) {
            Some(name) => name.to_string(),
            None => continue,
        };
        let id = &name[4..name.len() - 5];
        let text = fs::read_to_string(&request).unwrap_or_default();

        let answer = match parse_object(&text) {
            Some(fields) => {
                let command = fields.get("cmd").cloned().unwrap_or_default();
                let payload = fields.get("json").cloned().unwrap_or_default();
                dispatch(&command, &payload)
            }
            None => failure("Bad request: this is not a JSON object"),
        };

        fs::write(folder.join(format!("res-{id}.json")), answer)?;
        let _ = fs::remove_file(&request);
        answered += 1;
    }

    Ok(answered)
}

/// The widget tells a slow command from a dead host by this file's timestamp, so it has to keep
/// arriving even while a command blocks the loop above.
fn start_heartbeat(path: PathBuf) {
    std::thread::spawn(move || loop {
        let _ = fs::write(&path, format!("{} pid {}", local_stamp(), std::process::id()));
        sleep(Duration::from_secs(2));
    });
}

/// Local wall-clock time in the shape the widget parses: yyyy-MM-dd HH:mm:ss.fff.
fn local_stamp() -> String {
    let now = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .unwrap_or_default();
    let local_seconds = now.as_secs() as i64 + local_offset_minutes() * 60;
    let days = local_seconds.div_euclid(86_400);
    let rest = local_seconds.rem_euclid(86_400);
    let (year, month, day) = civil_from_days(days);
    format!(
        "{:04}-{:02}-{:02} {:02}:{:02}:{:02}.{:03}",
        year,
        month,
        day,
        rest / 3600,
        (rest % 3600) / 60,
        rest % 60,
        now.subsec_millis()
    )
}

/// Days since 1970-01-01 to a calendar date, without a date library.
fn civil_from_days(days: i64) -> (i64, u32, u32) {
    let z = days + 719_468;
    let era = if z >= 0 { z } else { z - 146_096 } / 146_097;
    let doe = (z - era * 146_097) as u64;
    let yoe = (doe - doe / 1_460 + doe / 36_524 - doe / 146_096) / 365;
    let year = yoe as i64 + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let day = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let month = if mp < 10 { mp + 3 } else { mp - 9 } as u32;
    (if month <= 2 { year + 1 } else { year }, month, day)
}

#[cfg(windows)]
fn local_offset_minutes() -> i64 {
    #[repr(C)]
    struct SystemTime {
        year: u16,
        month: u16,
        day_of_week: u16,
        day: u16,
        hour: u16,
        minute: u16,
        second: u16,
        milliseconds: u16,
    }

    #[repr(C)]
    struct TimeZoneInformation {
        bias: i32,
        standard_name: [u16; 32],
        standard_date: SystemTime,
        standard_bias: i32,
        daylight_name: [u16; 32],
        daylight_date: SystemTime,
        daylight_bias: i32,
    }

    #[link(name = "kernel32")]
    extern "system" {
        fn GetTimeZoneInformation(info: *mut TimeZoneInformation) -> u32;
    }

    // Windows reports minutes to add to local time to reach UTC; the widget wants the other way.
    unsafe {
        let mut info: TimeZoneInformation = std::mem::zeroed();
        let state = GetTimeZoneInformation(&mut info);
        let extra = if state == 2 { info.daylight_bias as i64 } else { info.standard_bias as i64 };
        -(info.bias as i64 + extra)
    }
}

#[cfg(not(windows))]
fn local_offset_minutes() -> i64 {
    0
}

fn dispatch(command: &str, _payload: &str) -> String {
    match command {
        "ping" => success(&format!(
            "{{\"version\":{},\"host\":\"rs-{}\"}}",
            PROTOCOL_VERSION,
            env!("CARGO_PKG_VERSION")
        )),
        "" => failure("no command in the request"),
        other => failure(&format!(
            "the Rust host does not do \"{other}\" yet; the C# host still answers it"
        )),
    }
}

fn success(json: &str) -> String {
    format!("{{\"ok\":true,\"json\":\"{}\"}}", escape(json))
}

fn failure(message: &str) -> String {
    format!("{{\"ok\":false,\"error\":\"{}\"}}", escape(message))
}

/// A flat JSON object of the fields this protocol uses. Values that are not strings are kept as
/// empty strings, because nothing in the protocol reads them.
fn parse_object(text: &str) -> Option<BTreeMap<String, String>> {
    let chars: Vec<char> = text.chars().collect();
    let mut i = skip_ws(&chars, 0);
    if chars.get(i) != Some(&'{') {
        return None;
    }
    i += 1;
    let mut fields = BTreeMap::new();

    loop {
        i = skip_ws(&chars, i);
        match chars.get(i) {
            Some('}') => return Some(fields),
            Some(',') => {
                i += 1;
                continue;
            }
            Some('"') => {}
            _ => return None,
        }

        let (key, next) = parse_string(&chars, i)?;
        i = skip_ws(&chars, next);
        if chars.get(i) != Some(&':') {
            return None;
        }
        i = skip_ws(&chars, i + 1);

        if chars.get(i) == Some(&'"') {
            let (value, next) = parse_string(&chars, i)?;
            fields.insert(key, value);
            i = next;
        } else {
            let (value, next) = parse_literal(&chars, i);
            fields.insert(key, value);
            i = next;
        }
    }
}

fn parse_string(chars: &[char], mut i: usize) -> Option<(String, usize)> {
    if chars.get(i) != Some(&'"') {
        return None;
    }
    i += 1;
    let mut out = String::new();

    while i < chars.len() {
        let ch = chars[i];
        if ch == '"' {
            return Some((out, i + 1));
        }
        if ch == '\\' {
            i += 1;
            match chars.get(i)? {
                '"' => out.push('"'),
                '\\' => out.push('\\'),
                '/' => out.push('/'),
                'n' => out.push('\n'),
                'r' => out.push('\r'),
                't' => out.push('\t'),
                'b' => out.push('\u{8}'),
                'f' => out.push('\u{c}'),
                'u' => {
                    let hex: String = chars.get(i + 1..i + 5)?.iter().collect();
                    let code = u32::from_str_radix(&hex, 16).ok()?;
                    out.push(char::from_u32(code)?);
                    i += 4;
                }
                _ => return None,
            }
            i += 1;
            continue;
        }
        out.push(ch);
        i += 1;
    }

    None
}

/// A number, `true`, `false` or `null`: read up to the next separator and keep it as text.
fn parse_literal(chars: &[char], mut i: usize) -> (String, usize) {
    let mut out = String::new();
    while i < chars.len() {
        let ch = chars[i];
        if ch == ',' || ch == '}' || ch == ' ' || ch == '\n' || ch == '\r' || ch == '\t' {
            break;
        }
        out.push(ch);
        i += 1;
    }
    (out, i)
}

fn skip_ws(chars: &[char], mut i: usize) -> usize {
    while i < chars.len() && matches!(chars[i], ' ' | '\n' | '\r' | '\t') {
        i += 1;
    }
    i
}

fn escape(text: &str) -> String {
    let mut out = String::with_capacity(text.len() + 8);
    for ch in text.chars() {
        match ch {
            '"' => out.push_str("\\\""),
            '\\' => out.push_str("\\\\"),
            '\n' => out.push_str("\\n"),
            '\r' => out.push_str("\\r"),
            '\t' => out.push_str("\\t"),
            c if (c as u32) < 0x20 => out.push_str(&format!("\\u{:04x}", c as u32)),
            c => out.push(c),
        }
    }
    out
}

/// Runs the parts that do not need a widget: parsing, escaping, and one full request round trip.
fn selftest() -> Result<(), String> {
    let tricky = "a \"quoted\" back\\slash\nand a tab\there";
    let wrapped = format!("{{\"cmd\":\"ping\",\"json\":\"{}\"}}", escape(tricky));
    let fields = parse_object(&wrapped).ok_or("the escaped object did not parse")?;
    if fields.get("json").map(String::as_str) != Some(tricky) {
        return Err(format!(
            "the round trip lost characters: {:?}",
            fields.get("json")
        ));
    }

    let folder = std::env::temp_dir().join(format!("ilionhud-rs-selftest-{}", std::process::id()));
    fs::create_dir_all(&folder).map_err(|e| e.to_string())?;
    fs::write(
        folder.join("req-selftest.json"),
        "{\"cmd\":\"ping\",\"json\":\"\"}",
    )
    .map_err(|e| e.to_string())?;
    serve_once(&folder).map_err(|e| e.to_string())?;
    let answer = fs::read_to_string(folder.join("res-selftest.json")).map_err(|e| e.to_string())?;
    let _ = fs::remove_dir_all(&folder);

    if !answer.contains("\"ok\":true") || !answer.contains("version") {
        return Err(format!("ping was not answered properly: {answer}"));
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_the_fields_the_widget_writes() {
        let fields = parse_object("{\"cmd\":\"ping\",\"json\":\"\"}").expect("parse");
        assert_eq!(fields.get("cmd").map(String::as_str), Some("ping"));
        assert_eq!(fields.get("json").map(String::as_str), Some(""));
    }

    #[test]
    fn keeps_an_escaped_payload_intact() {
        let payload = "{\"proxy\":\"dxgi.dll\",\"path\":\"C:\\\\Games\\\\a b\"}";
        let request = format!("{{\"cmd\":\"install\",\"json\":\"{}\"}}", escape(payload));
        let fields = parse_object(&request).expect("parse");
        assert_eq!(fields.get("json").map(String::as_str), Some(payload));
    }

    #[test]
    fn refuses_a_command_it_does_not_do() {
        let answer = dispatch("install", "");
        assert!(answer.contains("\"ok\":false"));
        assert!(answer.contains("does not do"));
    }

    #[test]
    fn answers_ping_with_the_contract_version() {
        // The answer carries the payload as an escaped string, so read it the way the widget does.
        let answer = dispatch("ping", "");
        let fields = parse_object(&answer).expect("the answer is a JSON object");
        assert_eq!(fields.get("ok").map(String::as_str), Some("true"));
        let payload = fields.get("json").cloned().unwrap_or_default();
        assert!(
            payload.contains(&format!("\"version\":{}", PROTOCOL_VERSION)),
            "payload: {payload}"
        );
    }

    #[test]
    fn ignores_whitespace_and_other_value_types() {
        let fields = parse_object("{\n  \"cmd\" : \"ping\" ,\n  \"n\" : 12,\n  \"on\" : true\n}")
            .expect("parse");
        assert_eq!(fields.get("cmd").map(String::as_str), Some("ping"));
        assert_eq!(fields.get("n").map(String::as_str), Some("12"));
        assert_eq!(fields.get("on").map(String::as_str), Some("true"));
    }

    #[test]
    fn turns_epoch_days_into_dates() {
        assert_eq!(civil_from_days(0), (1970, 1, 1));
        assert_eq!(civil_from_days(19_723), (2024, 1, 1));
        assert_eq!(civil_from_days(20_816), (2026, 12, 29));
    }

    #[test]
    fn the_stamp_is_the_shape_the_widget_parses() {
        let stamp = local_stamp();
        assert_eq!(stamp.len(), 23, "stamp: {stamp}");
        assert_eq!(&stamp[4..5], "-");
        assert_eq!(&stamp[10..11], " ");
        assert_eq!(&stamp[19..20], ".");
        assert!(stamp[..4].parse::<u32>().is_ok(), "stamp: {stamp}");
    }

    #[test]
    fn a_request_gets_an_answer_in_the_folder() {
        let folder = std::env::temp_dir().join(format!("ilionhud-rs-test-{}", std::process::id()));
        fs::create_dir_all(&folder).expect("temp dir");
        fs::write(folder.join("req-abc.json"), "{\"cmd\":\"ping\",\"json\":\"\"}").expect("write");

        let answered = serve_once(&folder).expect("serve");
        assert_eq!(answered, 1);

        let answer = fs::read_to_string(folder.join("res-abc.json")).expect("answer");
        assert!(answer.contains("\"ok\":true"));
        assert!(!folder.join("req-abc.json").exists());

        let _ = fs::remove_dir_all(&folder);
    }
}
