using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Ilion.Client;
using Ilion.Setup;

namespace IlionHud.Host;

/// <summary>
/// Everything the widget can ask for. All file work and all ILION logic lives here, in the
/// full-trust process; the widget only draws what this returns.
/// </summary>
public sealed class IlionBackend : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(15) };
    private readonly SetupEngine _engine;
    private readonly ArchTable _arch;
    private readonly SettingsSchema _schema;
    private readonly GpuArch? _gpu;

    // The author's own release and his published hashes (SHA256SUMS in the same release).
    private const string LossyZipUrl = "https://github.com/zgauthier2000/fsr4-shader-performance-overrides/releases/download/dll-2026-11-22/fsr4.1.2-igpu-cyboman-rdna3-2026-11-22.zip";
    private const string LossyZipSha = "d56a5c473b33ad7197beb52a09ee6a664abe6d84c29044068564c27962912e7d";
    private const string LossyDllSha = "29785bbb18e2f32a5574138b635ff7ace8dd3c4d1eebe469036d9e6e3343b8db";

    private List<string>? _pendingUpdate;
    private DateTime _lastUpdateCheck = DateTime.MinValue;
    private readonly PerfLog _log;
    private volatile string _logGame = "";
    private volatile string _logProfile = "default";

    private LibraryScan? _scan;
    private DateTime _scannedAt = DateTime.MinValue;
    private bool _installing;

    public string CatalogOrigin { get; }

    /// <summary>Raised when something the widget should show happens asynchronously (install finished).</summary>
    public event Action<JsonObject>? Notice;

    public IlionBackend()
    {
        Manifests.PublicKey = File.ReadAllText(AppPaths.Bundled("clave-publica.txt")).Trim();
        var baseManifest = Manifests.Parse<BaseManifest>(File.ReadAllText(AppPaths.Bundled("base-congelada.json")));
        var catalog = Manifests.ChooseCatalog(File.ReadAllText(AppPaths.Bundled("catalogo-2.json")));
        CatalogOrigin = catalog.Origin;

        using (var stream = File.OpenRead(AppPaths.Bundled("arquitecturas.json")))
            _arch = Gpu.Load(stream);

        _gpu = Gpu.Detect(_arch, Gpu.Installed()).Arch;
        _schema = SettingsSchema.Load(AppPaths.SchemaFile);
        _engine = new SetupEngine(AppPaths.EngineData, _http, baseManifest, catalog.Catalog);

        Log.Info($"Backend ready. GPU arch {_gpu?.Id ?? "unknown"}, catalog {CatalogOrigin}, ILION base {baseManifest.Engine.Version}.");

        _log = new PerfLog(() => _logGame, () => _logProfile);
    }

    // ------------------------------------------------------------------ status

    public JsonObject Status()
    {
        var scan = Scan(false);
        var running = GameLocator.Detect(scan);
        var game = running?.Game ?? LastGame(scan);
        if (game is not null) _logGame = game.Name;
        MaybeAutoUpdate(scan, running);

        var json = new JsonObject
        {
            ["host"] = "0.1.0",
            // Which build is answering, so "which build do you have?" is a question the screen answers.
            ["build"] = Updater.LocalBuild,
            ["catalog"] = CatalogOrigin,
            ["gpu"] = _gpu?.Nombre ?? _gpu?.Id ?? "unknown",
            ["libraryIssues"] = ToArray(scan.Issues),
        };

        if (game is null)
        {
            json["game"] = null;
            json["notes"] = new JsonArray("No game found in your libraries. Start a game, then reopen this widget.");
            return json;
        }

        var exeDir = running?.ExeDir ?? GuessExeDir(game);
        if (string.IsNullOrEmpty(exeDir))
        {
            json["game"] = new JsonObject
            {
                ["name"] = game.Name,
                ["platform"] = game.Platform,
                ["running"] = running is not null,
                ["exeDir"] = "",
            };
            json["notes"] = new JsonArray("The game folder could not be found. Start the game once, then press X to refresh.");
            return json;
        }

        var safety = AntiCheat.Scan(exeDir);
        var ini = IniFile.Load(Path.Combine(exeDir, "OptiScaler.ini"));
        var installed = SetupEngine.InstalledIlion(exeDir);
        var detection = OptiScalerDetection.Inspect(exeDir, null);

        json["game"] = new JsonObject
        {
            ["name"] = game.Name,
            ["platform"] = game.Platform,
            ["exe"] = Path.GetFileName(running?.ExePath ?? game.Executable ?? ""),
            ["exeDir"] = exeDir,
            ["running"] = running is not null,
        };

        json["variants"] = FsrVariants(exeDir);
        json["frameGen"] = FrameGenLayers(exeDir);
        json["latency"] = LatencyOptions(ini);
        json["fgPath"] = FrameGenPath(ini);
        json["capability"] = FrameGenCapability(exeDir);
        json["xaxMode"] = XaxModeMap();
        json["perf"] = AdlxProbe();

        // Steam's own Deck rating, when the game is on Steam. Cached for a month; the first
        // read is a background fetch, so the HUD never waits on Steam to draw a row.
        if (game.Platform.Equals("Steam", StringComparison.OrdinalIgnoreCase) && uint.TryParse(game.Id, out var appId))
        {
            var rating = DeckRating.Cached(appId);
            if (rating is not null)
            {
                json["deck"] = new JsonObject
                {
                    ["rating"] = rating,
                    ["appid"] = appId,
                    ["source"] = "Steam Deck compatibility: SteamOS, different chip, not tested on this Ally",
                };
            }

            DeckRating.RefreshInBackground(appId);
        }

        json["ilion"] = new JsonObject
        {
            ["installed"] = installed is not null,
            // Never null: the widget reads this as a string, and a null there cost him every tab.
            ["version"] = installed ?? "",
            ["binary"] = detection.Binary is null ? "" : Path.GetFileName(detection.Binary),
            ["ambiguous"] = detection.Ambiguous,
            ["ini"] = ini is not null,
        };

        // An OptiScaler that is not ILION: worth saying before he presses a button that rewrites it.
        if (installed is null && detection.Binary is not null)
        {
            json["oldOptiscaler"] = new JsonObject
            {
                ["binary"] = Path.GetFileName(detection.Binary),
                ["version"] = detection.Version,
                ["method"] = detection.Method,
                ["ambiguous"] = detection.Ambiguous,
                ["ini"] = detection.IniPath is null ? "" : Path.GetFileName(detection.IniPath),
                ["ilionVersion"] = _engine.Base.Engine.Version,
            };
        }

        // What the config actually asks for, so the HUD can say which model and variant are in play.
        if (ini is not null)
        {
            var variant = ini.Get("FSR", "Fsr4SrVariant");
            var forceModel = ini.Get("FSR", "Fsr4ForceModel");
            json["fsr4"] = new JsonObject
            {
                ["variant"] = variant,
                ["forceModel"] = forceModel,
                ["text"] = "FSR 4: " + (string.IsNullOrWhiteSpace(variant) ? "default build" : variant) +
                           ", model " + (string.IsNullOrWhiteSpace(forceModel) ? "auto" : forceModel) +
                           " (auto is INT8 on RDNA 3, set by ILION itself)",
            };
        }

        // What the OptiScaler wiki lists for this game, as facts and a link.
        var note = GameNotes.Find(game.Name);
        if (note is not null)
        {
            json["gameNote"] = new JsonObject
            {
                ["text"] = GameNotes.Describe(note),
                ["compatibility"] = note.Compatibility,
                ["source"] = note.Source,
                ["checked"] = note.Checked,
            };
        }

        // MFG Unlocker's own known issues that apply here, each with its page and read date.
        var known = GameNotes.KnownIssuesFor(game.Name);
        if (known.Count > 0)
        {
            var notes = new JsonArray();
            foreach (var issue in known)
                notes.Add(new JsonObject
                {
                    ["text"] = issue.Text,
                    ["source"] = issue.Source,
                    ["checked"] = issue.Checked,
                });
            json["mfgNotes"] = notes;
        }

        // What Windows recorded about the last crash of this game, and the config copies we kept.
        var exeName = Path.GetFileName(running?.ExePath ?? game.Executable ?? "");
        var crash = CrashReports.Find(exeName, TimeSpan.FromDays(7));
        if (crash is not null)
        {
            json["crash"] = new JsonObject
            {
                ["when"] = crash.When,
                ["module"] = crash.Module,
                ["moduleVersion"] = crash.ModuleVersion,
                ["summary"] = CrashReports.Describe(crash),
            };
        }

        var iniBackups = new JsonArray();
        foreach (var backup in IniBackups(exeDir)) iniBackups.Add(JsonValue.Create(Path.GetFileName(backup)));
        json["iniBackups"] = iniBackups;

        var backups = new JsonArray();
        foreach (var backup in OldOptiScalerBackup.List(game.Name))
        {
            backups.Add(new JsonObject
            {
                ["id"] = backup.Id,
                ["when"] = backup.When,
                ["files"] = backup.Files.Count,
            });
        }
        json["oldBackups"] = backups;

        json["safety"] = new JsonObject
        {
            ["antiCheat"] = safety.Found,
            ["markers"] = ToArray(safety.Markers),
            ["protected"] = safety.Protected,
            ["writable"] = safety.Writable,
            ["problem"] = safety.Problem,
        };

        json["settings"] = Settings(ini, DetectedApi(running?.ExePath ?? game.Executable));
        json["notes"] = Notes(safety, installed, ini);

        // Warn only: what else on this machine can take frames away from the game. Nothing is changed.
        var conflicts = new JsonArray();
        foreach (var conflict in Conflicts.Scan(exeDir))
            conflicts.Add(new JsonObject { ["what"] = conflict.What, ["why"] = conflict.Why });
        json["conflicts"] = conflicts;

        if (running is not null) SaveLastGame(game);
        return json;
    }

    /// <summary>Only rows whose section and key already exist in this game's OptiScaler.ini.</summary>
    private JsonArray Settings(IniFile? ini, string api)
    {
        var rows = new JsonArray();
        if (ini is null) return rows;

        foreach (var row in _schema.Rows)
        {
            // One upscaler per API: show the one this game can use, plus the rows that are API-free.
            if (row.Api.Length > 0 && !string.Equals(row.Api, api, StringComparison.OrdinalIgnoreCase)) continue;

            var value = ini.Get(row.Section, row.Key);
            if (value is null) continue;

            rows.Add(new JsonObject
            {
                ["id"] = row.Id,
                ["label"] = row.Label,
                ["sub"] = row.Sub,
                ["kind"] = row.Kind,
                ["value"] = value,
                ["options"] = ToArray(row.Options),
                ["step"] = row.Step,
                ["min"] = row.Min,
                ["max"] = row.Max,
            });
        }

        return rows;
    }

    public JsonObject SetSetting(string id, string value)
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var row = _schema.Rows.FirstOrDefault(r => r.Id == id);
        if (row is null) return Fail($"Unknown setting '{id}'.");

        var path = Path.Combine(exeDir, "OptiScaler.ini");
        var ini = IniFile.Load(path);
        if (ini is null) return Fail("This game has no OptiScaler.ini yet. Install ILION first.");

        if (!ini.Has(row.Section, row.Key))
            return Fail($"{row.Section}/{row.Key} is not in this game's OptiScaler.ini.");

        if (!ini.Set(row.Section, row.Key, value))
            return Ok(new JsonObject { ["id"] = id, ["value"] = value, ["changed"] = false, ["restart"] = false });

        IniSafety.FixUnsafe(ini);
        ini.Save(path);
        Log.Info($"Set {row.Section}/{row.Key}={value} in {exeDir}.");

        return Ok(new JsonObject
        {
            ["id"] = id,
            ["value"] = value,
            ["changed"] = true,
            ["restart"] = RestartNeeded(row),
        });
    }

    /// <summary>OptiScaler reads these once at startup, so the game has to be restarted to see them.</summary>
    /// <remarks>
    /// fakenvapi belongs here for a harder reason than the rest: NoExcuse-FG's notes report a use-after-free
    /// in AntiLag2::deinit when OptiScaler switches to LatencyFlex mid-game and frees its dxgi proxy object.
    /// A latency path is therefore only ever changed between runs, never inside one.
    /// </remarks>
    private static bool RestartNeeded(SettingRow row) =>
        row.Section is "Upscalers" or "FrameGen" or "Libraries" or "fakenvapi";

    // ------------------------------------------------------------------ verify

    public JsonObject Verify()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null || exeDir is null) return Fail("No game selected.");

        var current = OptiScalerDetection.Inspect(exeDir, null);
        if (current.Binary is null)
            return Ok(new JsonObject
            {
                ["installed"] = false,
                ["items"] = new JsonArray(),
                ["summary"] = "ILION is not installed in this game.",
            });

        var items = new JsonArray();
        var errors = 0;
        var warns = 0;
        foreach (var item in _engine.Verify(game, exeDir, current))
        {
            if (item.State == Level.Error) errors++;
            if (item.State == Level.Warn) warns++;
            items.Add(new JsonObject
            {
                ["area"] = VerifyText.Area(item.Area),
                ["what"] = item.What,
                ["state"] = item.State.ToString(),
                ["detail"] = VerifyText.Message(item.Detail),
            });
        }

        return Ok(new JsonObject
        {
            ["installed"] = true,
            ["items"] = items,
            ["errors"] = errors,
            ["warnings"] = warns,
            ["summary"] = errors == 0 && warns == 0 ? "Everything matches the ILION base." : $"{errors} problems, {warns} warnings.",
        });
    }

    // ------------------------------------------------------------------ install

    /// <summary>
    /// Answers straight away and finishes in the background, because a first install downloads
    /// and hashes the whole base and can take minutes. The result arrives as a Notice.
    /// </summary>
    public JsonObject Install(string proxy = "dxgi.dll")
    {
        var game = CurrentGame(out var exeDir);
        if (game is null || exeDir is null) return Fail("No game selected.");
        if (_installing) return Fail("An install is already running.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game folder is protected.");
        if (!safety.Writable) return Fail(safety.Problem ?? "This game folder is not writable.");
        if (safety.Found)
            return Fail("Anti-cheat found in this game (" + string.Join(", ", safety.Markers) +
                        "). The HUD will not modify an anti-cheat protected game.");

        var existing = SetupEngine.InstalledIlion(exeDir);
        if (existing is not null)
            return Fail($"ILION {existing} is already installed here. Use Verify, or open ILION Setup on the desktop to change it.");

        // Anything already here is saved before the engine replaces it, and a failed save stops the install.
        var existingOpti = OptiScalerDetection.Inspect(exeDir, null);
        if (existingOpti.Binary is not null)
        {
            try
            {
                OldOptiScalerBackup.Create(exeDir, game.Name, existingOpti.Binary, existingOpti.Version);
            }
            catch (Exception ex)
            {
                Log.Error("Could not save the OptiScaler that is already here", ex);
                return Fail("Could not save the OptiScaler that is already in this game, so nothing was changed: " + ex.Message);
            }
        }

        _installing = true;
        _ = Task.Run(async () =>
        {
            JsonObject notice;
            try
            {
                var roots = Scan(true).Games.Select(g => g.Root).Where(Directory.Exists).ToArray();
                var groups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // BatchRequest is what NewInstallAsync takes; an empty list means engine plus base only.
                var mods = Array.Empty<BatchRequest>();

                var result = await _engine.NewInstallAsync(
                    game, exeDir, _engine.RemoteEngine, proxy, groups, mods, _gpu, roots, null, CancellationToken.None);

                notice = result.Error is { } error
                    ? new JsonObject { ["kind"] = "install", ["ok"] = false, ["message"] = error }
                    : new JsonObject
                    {
                        ["kind"] = "install",
                        ["ok"] = true,
                        ["message"] = $"ILION {result.Engine?.Version ?? "?"} installed.",
                        ["files"] = result.Engine?.Files.Length ?? 0,
                    };
                Log.Info($"Install {game.Name}: {notice["message"]}");
            }
            catch (Exception ex)
            {
                Log.Error("Install failed", ex);
                notice = new JsonObject { ["kind"] = "install", ["ok"] = false, ["message"] = ex.Message };
            }
            finally
            {
                _installing = false;
            }

            Notice?.Invoke(notice);
        });

        return Ok(new JsonObject { ["accepted"] = true, ["message"] = "Installing ILION. This can take a few minutes." });
    }

    // ------------------------------------------------------------------ rollback

    public JsonObject Rollback()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null || exeDir is null) return Fail("No game selected.");

        var id = SetupEngine.GameId(game);
        var operations = _engine.Operations.All(id);
        var candidate = operations.FirstOrDefault(o => o.Completed && !o.Restored);
        if (candidate is null) return Fail("There is nothing from ILION Setup to undo in this game.");

        try
        {
            var restored = _engine.Operations.Restore(candidate);
            Log.Info($"Rollback {game.Name}: {candidate.Label} -> {restored.State}");
            return Ok(new JsonObject { ["message"] = $"Undone: {candidate.Label}.", ["state"] = restored.State });
        }
        catch (Exception ex)
        {
            Log.Error("Rollback failed", ex);
            return Fail("ILION refused the rollback: " + ex.Message);
        }
    }

    /// <summary>
    /// Takes ILION back out of this game. It restores every change ILION Setup recorded for the game,
    /// newest first, through the engine's own journal: the same restore the rollback uses, repeated,
    /// with the engine's own guards (a later operation on the same files, a file that changed since,
    /// a damaged backup) stopping it rather than forcing anything through. Nothing is deleted that the
    /// journal cannot prove ILION wrote.
    /// </summary>
    public JsonObject Uninstall()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null || exeDir is null) return Fail("No game selected.");

        var id = SetupEngine.GameId(game);
        var pending = _engine.Operations.All(id).Where(o => o.Completed && !o.Restored).ToList();
        if (pending.Count == 0)
            return Fail("There is nothing from ILION Setup recorded in this game, so nothing was removed.");

        var removed = new JsonArray();
        string? stopped = null;

        foreach (var operation in pending)
        {
            var why = _engine.Operations.CanRestore(operation);
            if (why is not null)
            {
                stopped = operation.Label + ": " + why;
                break;
            }

            try
            {
                _engine.Operations.Restore(operation);
                removed.Add(JsonValue.Create(operation.Label));
                Log.Info("Uninstall step: restored " + operation.Label + " in " + game.Name);
            }
            catch (Exception ex)
            {
                Log.Error("Uninstall stopped at " + operation.Label, ex);
                stopped = operation.Label + ": " + ex.Message;
                break;
            }
        }

        var count = (int)removed.Count;
        var message = count == 0
            ? "Nothing was removed. " + (stopped ?? "")
            : $"Removed {count} of ILION's change(s) from {game.Name}." +
              (stopped is null ? " Restart the game." : " Stopped at " + stopped);

        return Ok(new JsonObject
        {
            ["removed"] = removed,
            ["count"] = count,
            ["stopped"] = stopped,
            ["restart"] = count > 0,
            ["message"] = message,
        });
    }

    // ------------------------------------------------------------------ best for Z1E

    /// <summary>
    /// Writes the best-for-Z1E set into this game's OptiScaler.ini, creating keys OptiScaler
    /// knows about but the file does not carry yet. Returns what changed, so the HUD can say so.
    /// </summary>
    public JsonObject ApplyBest()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var path = Path.Combine(exeDir, "OptiScaler.ini");
        var ini = IniFile.Load(path);
        if (ini is null) return Fail("This game has no OptiScaler.ini yet. Install ILION first.");

        var safety = AntiCheat.Scan(exeDir);
        var installed = SetupEngine.InstalledIlion(exeDir);

        // The two things the ini cannot carry are installed first, so the variant can be selected below.
        var parts = new JsonArray();
        if (installed is not null && !safety.Protected)
        {
            parts.Add(MessageOf(EnsureMfgUnlocker(game, exeDir)));
            parts.Add(MessageOf(AddLiteLossy()));
        }
        else
        {
            parts.Add(installed is null
                ? "Install ILION first: the Unlocker and Lite Lossy go into its folders."
                : "Anti-cheat game: nothing else was installed.");
        }

        // FGInput depends on the game: dlssg needs Streamline and nvngx_dlssg, so it is only used
        // when the game actually ships them. Otherwise the upscaler's own output feeds frame gen.
        var fgInput = HasDlssg(exeDir) ? BestZ1E.DllsgInput : BestZ1E.UpscalerInput;

        // Only select the variant when its folder is really there, so ILION is never pointed at nothing.
        var variantPath = Path.Combine(exeDir, "ILION", "FSR_Versions", BestZ1E.LossyVariant);
        var variant = File.Exists(Path.Combine(variantPath, "amd_fidelityfx_upscaler_dx12.dll")) ? BestZ1E.LossyVariant : null;

        var changed = new List<string>();
        foreach (var pair in BestZ1E.Map(fgInput, variant))
        {
            var cut = pair.Key.IndexOf('/');
            if (cut <= 0) continue;
            if (ini.Set(pair.Key.Substring(0, cut), pair.Key.Substring(cut + 1), pair.Value, createIfMissing: true))
                changed.Add(pair.Key);
        }

        if (IniSafety.FixUnsafe(ini)) changed.Add(IniSafety.Section + "/" + IniSafety.Key);

        var backup = changed.Count > 0 ? BackupIni(path) : null;
        if (changed.Count > 0) ini.Save(path);

        var store = ProfileFiles.Load(SetupEngine.GameId(game));
        store.Active = "default";
        ProfileFiles.Save(store);
        _logProfile = "Default (best for Z1E)";

        Log.Info($"Best for Z1E applied to {game.Name}: {changed.Count} key(s) written.");


        var written = new JsonArray();
        foreach (var key in changed) written.Add(JsonValue.Create(key));

        // XeFG needs these two libraries next to the game or in OptiScaler\.
        var missing = new JsonArray();
        foreach (var dll in new[] { "libxess_fg.dll", "libxell.dll" })
        {
            var beside = File.Exists(Path.Combine(exeDir, dll));
            var nested = File.Exists(Path.Combine(exeDir, "OptiScaler", dll));
            if (!beside && !nested) missing.Add(JsonValue.Create(dll));
        }

        return Ok(new JsonObject
        {
            ["changed"] = written,
            ["count"] = changed.Count,
            ["restart"] = changed.Count > 0,
            ["missingDlls"] = missing,
            ["fgInput"] = fgInput,
            ["unlocker"] = "The 3X ceiling needs MFG Unlocker; without it OptiScaler stays at 2X.",
            ["extras"] = parts,
            ["backup"] = backup,
            ["message"] = changed.Count == 0
                ? "XAX Mode was already on."
                : $"XAX Mode on ({changed.Count} keys). Restart the game to apply it." +
                  (backup is null ? "" : " Previous OptiScaler.ini kept as " + Path.GetFileName(backup) + "."),
        });
    }

    // ------------------------------------------------------------------ profiles

    public JsonObject Profiles()
    {
        var game = CurrentGame(out _);
        if (game is null) return Fail("No game selected.");

        var id = SetupEngine.GameId(game);
        var store = ProfileFiles.Load(id);

        var array = new JsonArray();
        foreach (var profile in store.Profiles)
        {
            array.Add(new JsonObject
            {
                ["id"] = profile.Id,
                ["name"] = profile.Name,
                ["basedOn"] = profile.BasedOn,
                ["updated"] = profile.Updated,
                ["keys"] = profile.Settings.Count,
                ["active"] = profile.Id == store.Active,
            });
        }

        return Ok(new JsonObject { ["game"] = id, ["active"] = store.Active, ["profiles"] = array });
    }

    /// <summary>Copies what is in the game's ini now into a new profile that starts from the active one.</summary>
    public JsonObject SaveProfile(string? name)
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var path = Path.Combine(exeDir, "OptiScaler.ini");
        var ini = IniFile.Load(path);
        if (ini is null) return Fail("This game has no OptiScaler.ini yet. Install ILION first.");

        var store = ProfileFiles.Load(SetupEngine.GameId(game));
        var profile = new Profile
        {
            Id = ProfileFiles.NewId(),
            Name = ProfileFiles.NewName(store, name ?? "My config"),
            BasedOn = store.Active,
            Updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
        };

        foreach (var entry in BestZ1E.Entries)
        {
            var value = ini.Get(entry.Section, entry.Key);
            if (value is not null) profile.Settings[entry.Section + "/" + entry.Key] = value;
        }

        foreach (var row in _schema.Rows)
        {
            var value = ini.Get(row.Section, row.Key);
            if (value is not null) profile.Settings[row.Section + "/" + row.Key] = value;
        }

        store.Profiles.Add(profile);
        store.Active = profile.Id;
        ProfileFiles.Save(store);
        _logProfile = profile.Name;

        return Ok(new JsonObject { ["id"] = profile.Id, ["name"] = profile.Name, ["keys"] = profile.Settings.Count, ["message"] = "Saved profile " + profile.Name + "." });
    }

    public JsonObject ApplyProfile(string? id)
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");
        if (string.IsNullOrEmpty(id)) return Fail("Which profile?");

        var path = Path.Combine(exeDir, "OptiScaler.ini");
        var ini = IniFile.Load(path);
        if (ini is null) return Fail("This game has no OptiScaler.ini yet. Install ILION first.");

        var store = ProfileFiles.Load(SetupEngine.GameId(game));
        var profile = store.Profiles.FirstOrDefault(p => p.Id == id);
        if (profile is null) return Fail("That profile is gone.");

        var changed = 0;
        foreach (var pair in profile.Settings)
        {
            var cut = pair.Key.IndexOf('/');
            if (cut <= 0) continue;
            if (ini.Set(pair.Key.Substring(0, cut), pair.Key.Substring(cut + 1), pair.Value, createIfMissing: true)) changed++;
        }

        if (IniSafety.FixUnsafe(ini)) changed++;

        if (changed > 0) BackupIni(path);
        if (changed > 0) ini.Save(path);

        store.Active = profile.Id;
        ProfileFiles.Save(store);
        _logProfile = profile.Name;

        return Ok(new JsonObject { ["id"] = profile.Id, ["name"] = profile.Name, ["count"] = changed, ["restart"] = changed > 0, ["message"] = $"Profile {profile.Name} applied ({changed} keys). Restart the game." });
    }

    public JsonObject DeleteProfile(string? id)
    {
        var game = CurrentGame(out _);
        if (game is null) return Fail("No game selected.");
        if (id == "default") return Fail("Default cannot be deleted.");

        var store = ProfileFiles.Load(SetupEngine.GameId(game));
        var profile = store.Profiles.FirstOrDefault(p => p.Id == id);
        if (profile is null) return Fail("That profile is gone.");

        store.Profiles.Remove(profile);
        if (store.Active == profile.Id) store.Active = "default";
        ProfileFiles.Save(store);

        return Ok(new JsonObject { ["message"] = "Deleted " + profile.Name + "." });
    }

    // ------------------------------------------------------------------ log bundle

    public JsonObject ZipLogs()
    {
        try
        {
            var zip = PerfLog.ZipLogs();
            Log.Info("Log bundle: " + zip);
            return Ok(new JsonObject { ["path"] = zip, ["message"] = "Log bundle saved: " + zip });
        }
        catch (Exception ex)
        {
            Log.Error("Log bundle failed", ex);
            return Fail("Could not zip the logs: " + ex.Message);
        }
    }

    /// <summary>
    /// Copies OptiScaler.ini beside itself before anything writes to it. Editing a file in place
    /// is the one change the engine's Undo cannot cover, so the copy is what makes it reversible.
    /// </summary>
    private static string? BackupIni(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;

            var backup = path + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            if (File.Exists(backup)) return backup;

            File.Copy(path, backup);
            Log.Info("OptiScaler.ini backed up to " + Path.GetFileName(backup));
            return backup;
        }
        catch (Exception ex)
        {
            Log.Warn("Could not back up OptiScaler.ini: " + ex.Message);
            return null;
        }
    }

    /// <summary>True when the game ships what the dlssg input needs.</summary>
    private static bool HasDlssg(string exeDir)
    {
        var candidates = new[]
        {
            Path.Combine(exeDir, "nvngx_dlssg.dll"),
            Path.Combine(exeDir, "sl.interposer.dll"),
            Path.Combine(exeDir, "streamline"),
            Path.Combine(exeDir, "OptiScaler", "streamline"),
        };

        return candidates.Any(c => File.Exists(c) || Directory.Exists(c));
    }

    /// <summary>
    /// The FSR 4 builds ILION can actually load, read the same way ILION reads them: a folder per
    /// build under ILION\Escaladores\FSR4 (or the older ILION\FSR_Versions) holding the FSR dll.
    /// This is what makes "is Lite Lossy installed?" answerable without guessing.
    /// </summary>
    /// <summary>
    /// NoExcuse-FG, only where nothing else can hook: DX11 games with no frame generation at all. It is
    /// downloaded from its author's own release (never shipped here, its licence forbids redistributing
    /// binaries) and it ghosts on hands and fast objects, so the row that calls this carries that warning.
    /// Its shader cache is built once by the package's own install_game.bat, which this does not run: the
    /// answer says whether the cache is there yet instead of claiming the job is finished.
    /// </summary>
    public JsonObject AddNoExcuse()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game is protected by anti-cheat, so nothing is written.");

        if (SetupEngine.InstalledIlion(exeDir) is null)
            return Fail("Install ILION in this game first; NoExcuse-FG goes into its custom provider folder.");

        var recipe = ModInstaller.Known.FirstOrDefault(m => m.Name.StartsWith("NoExcuse", StringComparison.OrdinalIgnoreCase));
        if (recipe is null) return Fail("This build has no NoExcuse-FG recipe.");

        try
        {
            var roots = Scan(true).Games.Select(g => g.Root).Where(Directory.Exists).ToArray();
            var requests = new[] { new BatchRequest(recipe) };

            var installer = new ModInstaller(_engine.Http, _engine.Data, _engine.Operations);
            var result = ModBatch.RunAsync(installer, _engine.Operations, _engine.Updates,
                SetupEngine.GameId(game), exeDir, requests, roots, null, CancellationToken.None).GetAwaiter().GetResult();

            var folder = Path.Combine(exeDir, "OptiScaler", "custom", "NoExcuse-FG");
            if (!Directory.Exists(folder))
            {
                var error = result.Failed.Length > 0 ? result.Failed[0].Error : "ILION did not finish the install.";
                return Fail("NoExcuse-FG: " + error);
            }

            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RDNA3 MFG");
            var compiled = Directory.Exists(cache) && Directory.EnumerateFileSystemEntries(cache).Any();

            return Ok(new JsonObject
            {
                ["path"] = folder,
                ["cache"] = cache,
                ["compiled"] = compiled,
                ["message"] = compiled
                    ? "NoExcuse-FG is installed and its shader cache is already there. Choose it in OptiScaler as the frame generation provider, then restart the game."
                    : "NoExcuse-FG is installed, but its one-time shader compile has not run yet. Open the package's own install_game.bat from the folder it was downloaded to (not PowerShell), wait for it to finish, then come back: the cache appears in " + cache + ". Until it does, frame generation will not start.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("NoExcuse-FG install failed", ex);
            return Fail("NoExcuse-FG: " + ex.Message);
        }
    }

    /// <summary>
    /// The catalog mods this game already has, each with the newest release tag its own repository
    /// publishes. One mod at a time, so a repository that cannot be reached names itself instead of
    /// taking the whole list down with it. Only the mod that writes its version into a folder name
    /// claims one; the rest say installed and nothing more.
    /// </summary>
    public JsonObject ModVersions()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var list = new JsonArray();
        foreach (var mod in ModInstaller.Known)
        {
            bool present;
            try { present = ModInstaller.Installed(mod, exeDir); }
            catch { present = false; }
            if (!present) continue;

            var item = new JsonObject
            {
                ["name"] = mod.Short ?? mod.Name,
                ["repo"] = mod.Repository,
                ["installed"] = mod.Repository.Equals("dashdogy/MFG-Unlocker", StringComparison.OrdinalIgnoreCase)
                    ? MfgFolderTag(exeDir)
                    : "",
                ["latest"] = "",
                ["error"] = "",
            };

            try
            {
                var url = "https://api.github.com/repos/" + mod.Repository + "/releases/latest";
                var body = _engine.Http.GetStringAsync(url).GetAwaiter().GetResult();
                var parsed = JsonNode.Parse(body) as JsonObject;
                item["latest"] = parsed == null ? "" : (parsed["tag_name"]?.GetValue<string>() ?? "");
            }
            catch (Exception ex)
            {
                item["error"] = ex.Message;
            }

            list.Add(item);
        }

        return Ok(new JsonObject { ["mods"] = list, ["count"] = list.Count });
    }

    /// <summary>The version MFG Unlocker's own folder name carries, or nothing when there is no such folder.</summary>
    private static string MfgFolderTag(string exeDir)
    {
        try
        {
            var root = Path.Combine(exeDir, "OptiScaler", "plugins", "XeMFG");
            if (!Directory.Exists(root)) return "";

            foreach (var folder in Directory.EnumerateDirectories(root, "dashdogy-*").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(folder);
                if (File.Exists(Path.Combine(folder, "MFGUnlocker.asi"))) return name.Length > 9 ? name.Substring(9) : name;
            }
        }
        catch { }

        return "";
    }

    /// <summary>
    /// What this game can feed frame generation with, from files that are actually in its folder. This is
    /// the per-game half of the compatibility ladder: the inputs decide which tier a game is in, and the
    /// tier decides what the one-button press is allowed to promise. Only presence is reported - a game can
    /// ship Streamline and still never hand over a HUD-less image, and nothing here guesses at that.
    /// </summary>
    private static JsonObject FrameGenCapability(string exeDir)
    {
        var inputs = new JsonArray();

        void Found(string name, string file)
        {
            inputs.Add(new JsonObject { ["name"] = name, ["file"] = file });
        }

        bool Has(params string[] candidates) =>
            candidates.Any(c => File.Exists(Path.Combine(exeDir, c)) || Directory.Exists(Path.Combine(exeDir, c)));

        if (Has("nvngx_dlssg.dll", "sl.interposer.dll", "streamline", @"OptiScaler\streamline"))
            Found("DLSSG through Streamline", Has("nvngx_dlssg.dll") ? "nvngx_dlssg.dll" : "sl.interposer.dll");
        if (Has("nvngx_dlss.dll"))
            Found("DLSS upscaling", "nvngx_dlss.dll");
        if (Has("libxess.dll", "libxess_dx11.dll"))
            Found("XeSS", Has("libxess.dll") ? "libxess.dll" : "libxess_dx11.dll");
        if (Has("amd_fidelityfx_upscaler_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll", "ffx_fsr3upscaler_x64.dll"))
            Found("FSR", "amd_fidelityfx_upscaler_dx12.dll");

        // The ladder, as far as files can decide it. The API is not read here, so the two tiers that
        // depend on it say so instead of guessing.
        var names = new List<string>();
        for (var i = 0; i < inputs.Count; i++)
        {
            var name = inputs[i] is JsonObject item ? (item["name"]?.GetValue<string>() ?? "") : "";
            if (name.Length > 0) names.Add(name);
        }

        var tier = names.Any(n => n.StartsWith("DLSSG", StringComparison.Ordinal)) ? "A"
            : names.Any(n => n.StartsWith("DLSS", StringComparison.Ordinal)) ? "B"
            : names.Count > 0 ? "C" : "unknown";

        return new JsonObject
        {
            ["inputs"] = inputs,
            ["count"] = inputs.Count,
            ["tier"] = tier,
            ["tierNote"] = tier switch
            {
                "A" => "Tier A: the game ships DLSSG, so frame gen can be fed the way the one-button press expects.",
                "B" => "Tier B: DLSS upscaling only. Frame gen has to be fed from the upscaler or MFG Unlocker's own input, and the HUD fix costs a pass.",
                "C" => "Tier C: only FSR or XeSS inputs. Frame gen needs a valid depth and velocity image, which is what decides whether it looks right.",
                _ => "No frame-generation input found in this folder yet. That is normal before ILION is installed, or for a game that ships none.",
            },
        };
    }

    /// <summary>
    /// The frame-generation path this game is set to, and whether it is the one he confirmed as the
    /// snappiest on this chip: DLSSG through Streamline in, XeFG out. Read from the ini, never assumed.
    /// </summary>
    private static JsonObject FrameGenPath(IniFile? ini)
    {
        var input = ini?.Get("FrameGen", "FGInput") ?? "";
        var output = ini?.Get("FrameGen", "FGOutput") ?? "";

        var onPath = input.Equals("dlssg", StringComparison.OrdinalIgnoreCase)
                     && output.Equals("xefg", StringComparison.OrdinalIgnoreCase);

        return new JsonObject
        {
            ["input"] = input,
            ["output"] = output,
            ["onPath"] = onPath,
        };
    }

    /// <summary>
    /// Which latency outputs this game's own OptiScaler.ini actually offers. A row that names an output
    /// the build does not have would be a promise the file cannot keep, so the screen lists what exists.
    /// </summary>
    private static JsonObject LatencyOptions(IniFile? ini)
    {
        var available = new JsonArray();
        if (ini is not null)
        {
            void Check(string name, string section, string key)
            {
                var value = ini.Get(section, key);
                if (!string.IsNullOrEmpty(value))
                    available.Add(new JsonObject { ["name"] = name, ["key"] = section + "/" + key, ["value"] = value });
            }

            Check("XeLL", "fakenvapi", "ForceXeLL");
            Check("LatencyFlex 2", "fakenvapi", "ForceLatencyFlex");
            Check("Anti-Lag 2", "fakenvapi", "ForceAntiLag2");
            Check("HUD-less off", "FrameGen", "DisableHudless");
            Check("FG debug view", "FrameGen", "DebugView");
        }

        return new JsonObject { ["available"] = available, ["count"] = available.Count };
    }

    /// <summary>
    /// The frame-generation replacements this game actually has on disk. Two of them at once can fight
    /// each other, and nothing on the screen said so. Only files a known mod writes are counted.
    /// </summary>
    private static JsonObject FrameGenLayers(string exeDir)
    {
        var layers = new JsonArray();

        void Add(string name, string relative)
        {
            try
            {
                if (File.Exists(Path.Combine(exeDir, relative)))
                    layers.Add(new JsonObject { ["name"] = name, ["file"] = relative });
            }
            catch { }
        }

        // MFG Unlocker keeps one folder per version under plugins\XeMFG; any of them is a loaded layer.
        try
        {
            var root = Path.Combine(exeDir, "OptiScaler", "plugins", "XeMFG");
            if (Directory.Exists(root))
            {
                foreach (var folder in Directory.EnumerateDirectories(root, "dashdogy-*").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    if (!File.Exists(Path.Combine(folder, "MFGUnlocker.asi"))) continue;
                    var name = Path.GetFileName(folder);
                    layers.Add(new JsonObject
                    {
                        ["name"] = "MFG Unlocker " + (name.Length > 9 ? name.Substring(9) : name),
                        ["file"] = @"OptiScaler\plugins\XeMFG\" + name + @"\MFGUnlocker.asi",
                    });
                    break;
                }
            }
        }
        catch { }

        Add("DLSS-G to FSR 3", @"OptiScaler\dlssg_to_fsr3_amd_is_better.dll");
        Add("XeFG for XMX", @"OptiScaler\custom\XeMFG XMX\dlssg\dlssg_to_xefg_intel_is_better.dll");
        Add("DLSSG to XeFG", @"OptiScaler\custom\DLSSG-XeFG\dlssg\dlssg_to_xefg_intel_is_better.dll");
        Add("DLSS Enabler", @"OptiScaler\dlss-enabler-headless.dll");

        var count = (int)layers.Count;
        return new JsonObject
        {
            ["layers"] = layers,
            ["count"] = count,
            ["warning"] = count > 1
                ? "This game has " + count + " frame-generation replacements. OptiScaler loads the one selected in its ini; the others can fight it, so leave one selected."
                : "",
        };
    }

    /// <summary>
    /// Whether the machine can report GPU power and frame rate at all. ADLX is AMD's own monitoring
    /// library and ships with the driver; without it those two numbers have no source, and the widget says
    /// so instead of writing a zero. This only looks for the library and reads its file version - it does
    /// not call into it, so nothing here can fail in a game.
    /// </summary>
    private static JsonObject AdlxProbe()
    {
        var found = new JsonArray();
        try
        {
            var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (!string.IsNullOrEmpty(system32) && Directory.Exists(system32))
            {
                foreach (var file in Directory.EnumerateFiles(system32, "adlx*.dll").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var version = "";
                    try { version = System.Diagnostics.FileVersionInfo.GetVersionInfo(file).FileVersion ?? ""; }
                    catch { }

                    found.Add(new JsonObject { ["file"] = Path.GetFileName(file), ["version"] = version });
                }
            }
        }
        catch { }

        return new JsonObject
        {
            ["adlx"] = found,
            ["count"] = found.Count,
            ["note"] = found.Count > 0
                ? "ADLX is on this machine, so GPU power and frame rate have a documented source; reading them is not built yet."
                : "No ADLX library found, so GPU power and frame rate have no documented source here. The log says NO DATA for them rather than a zero.",
        };
    }

    /// <summary>Exactly the keys one press of XAX Mode writes, taken from the table the press uses.</summary>
    private static JsonObject XaxModeMap()
    {
        var keys = new JsonArray();
        foreach (var entry in BestZ1E.Entries)
            keys.Add(new JsonObject { ["key"] = entry.Section + "/" + entry.Key, ["value"] = entry.Value, ["why"] = entry.Why });

        return new JsonObject { ["keys"] = keys, ["count"] = keys.Count };
    }

    private static JsonArray FsrVariants(string exeDir)
    {
        var list = new JsonArray();
        // What the engine reads (FSR4Versions.h): ILION\FSR_Versions, then the older OptiScaler\FSR4.
        var roots = new[]
        {
            Path.Combine(exeDir, "ILION", "FSR_Versions"),
            Path.Combine(exeDir, "OptiScaler", "FSR4"),
            Path.Combine(exeDir, "ILION", "Escaladores", "FSR4"),
        };

        foreach (var root in roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;

                foreach (var folder in Directory.EnumerateDirectories(root).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var dll = Path.Combine(folder, "amd_fidelityfx_upscaler_dx12.dll");
                    if (!File.Exists(dll)) dll = Path.Combine(folder, "amdxcffx64.dll");
                    if (!File.Exists(dll)) continue;

                    list.Add(new JsonObject
                    {
                        ["name"] = Path.GetFileName(folder),
                        ["file"] = Path.GetFileName(dll),
                        ["mb"] = Math.Round(new FileInfo(dll).Length / 1024.0 / 1024.0, 1),
                        ["legacy"] = root.EndsWith("Escaladores", StringComparison.OrdinalIgnoreCase),
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Could not list FSR builds under " + root + ": " + ex.Message);
            }
        }

        return list;
    }

    // ------------------------------------------------------------------ FSR 4 Lite lossy

    /// <summary>
    /// zgauthier2000's 4.1.2l-lossy build, from the author's own release, into the folder ILION
    /// reads its FSR 4 variants from. Nothing is bundled with this widget: it is fetched when the
    /// user asks, checked against the author's published SHA-256, and then ILION lists it.
    ///
    /// Offline games only. The build changes the picture and the author's own WARNING says not to
    /// use it online, so an anti-cheat game is refused here rather than warned about.
    /// </summary>
    public JsonObject AddLiteLossy()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game is protected by anti-cheat, so nothing is written.");

        if (SetupEngine.InstalledIlion(exeDir) is null)
            return Fail("Install ILION in this game first; the build goes into its variant folder.");

        // The engine's own reader: ILION\FSR_Versions\<name>\amd_fidelityfx_upscaler_dx12.dll
        var target = Path.Combine(exeDir, "ILION", "FSR_Versions", BestZ1E.LossyVariant);
        var temp = Path.Combine(Path.GetTempPath(), "ilion-hud-fsr4l-lossy.zip");
        var dll = Path.Combine(target, "amd_fidelityfx_upscaler_dx12.dll");

        // XAX Mode asks for this every time it runs, and the download is 105 MB on a handheld. When
        // the copy already there is the author's, by hash, there is nothing to fetch.
        if (File.Exists(dll))
        {
            string present;
            using (var stream = File.OpenRead(dll)) present = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (present.Equals(LossyDllSha, StringComparison.OrdinalIgnoreCase))
                return Ok(new JsonObject
                {
                    ["path"] = target,
                    ["sha256"] = present,
                    ["skipped"] = true,
                    ["message"] = "FSR 4 Lite Lossy is already in this game and matches the author's SHA-256, so the download was skipped.",
                });
        }

        try
        {
            Log.Info("Fetching the FSR 4 Lite lossy build from " + LossyZipUrl);

            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            using (var response = http.GetAsync(LossyZipUrl, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                if (!response.IsSuccessStatusCode)
                    return Fail($"The author's release answered {(int)response.StatusCode}. Nothing was written.");

                using var file = File.Create(temp);
                response.Content.CopyToAsync(file).GetAwaiter().GetResult();
            }

            string zipHash;
            using (var stream = File.OpenRead(temp)) zipHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

            if (!zipHash.Equals(LossyZipSha, StringComparison.OrdinalIgnoreCase))
                return Fail("The download does not match the author's SHA-256, so nothing was written. Try again later.");

            Directory.CreateDirectory(target);

            using (var archive = ZipFile.OpenRead(temp))
            {
                foreach (var name in new[] { "4.1.2l-lossy/amd_fidelityfx_upscaler_dx12.dll", "4.1.2l-lossy/WARNING.txt", "NOTICE.md" })
                {
                    var entry = archive.GetEntry(name);
                    if (entry is null) continue;
                    entry.ExtractToFile(Path.Combine(target, Path.GetFileName(name)), true);
                }
            }

            if (!File.Exists(dll)) return Fail("The archive did not contain the FSR dll. Nothing was written.");

            string dllHash;
            using (var stream = File.OpenRead(dll)) dllHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

            if (!dllHash.Equals(LossyDllSha, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(dll);
                return Fail("The FSR dll does not match the author's SHA-256, so it was removed again.");
            }

            Log.Info("FSR 4 Lite lossy installed to " + target);
            return Ok(new JsonObject
            {
                ["path"] = target,
                ["sha256"] = dllHash,
                ["message"] = "Lite Lossy installed as " + BestZ1E.LossyVariant + ". XAX Mode selects it.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("Lite Lossy install failed", ex);
            return Fail("Could not install it: " + ex.Message);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    /// <summary>
    /// MFG Unlocker 1.8.2, the author's newest, installed as a separate experimental variant. The same
    /// recipe the catalog uses, pinned to that tag, so it lands in its own folder beside 1.7.0 and the
    /// default does not move. He asked for it as an option to test, not as the new default.
    /// </summary>
    public JsonObject AddMfgVariant()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game is protected by anti-cheat, so nothing is written.");

        if (SetupEngine.InstalledIlion(exeDir) is null)
            return Fail("Install ILION in this game first; the variant goes into its plugin folder.");

        var recipe = ModInstaller.Known.FirstOrDefault(m => m.Name.Equals("MFG-Unlocker", StringComparison.OrdinalIgnoreCase));
        if (recipe is null) return Fail("This build has no MFG-Unlocker recipe.");

        try
        {
            var pinned = recipe with { Tag = MfgExperimentalTag };
            var roots = Scan(true).Games.Select(g => g.Root).Where(Directory.Exists).ToArray();
            var requests = new[] { new BatchRequest(pinned) };

            var installer = new ModInstaller(_engine.Http, _engine.Data, _engine.Operations);
            var result = ModBatch.RunAsync(installer, _engine.Operations, _engine.Updates,
                SetupEngine.GameId(game), exeDir, requests, roots, null, CancellationToken.None).GetAwaiter().GetResult();

            var folder = Path.Combine(exeDir, "OptiScaler", "plugins", "XeMFG", "dashdogy-" + MfgExperimentalTag);
            if (Directory.Exists(folder))
                return Ok(new JsonObject
                {
                    ["path"] = folder,
                    ["tag"] = MfgExperimentalTag,
                    ["message"] = "MFG Unlocker " + MfgExperimentalTag + " installed beside the default. In ILION, set Frame Generation > XeMFG variant to the dashdogy " + MfgExperimentalTag + " folder; XAX Mode still installs 1.7.0.",
                });

            var error = result.Failed.Length > 0 ? result.Failed[0].Error : "ILION did not finish the install.";
            return Fail("MFG Unlocker " + MfgExperimentalTag + ": " + error);
        }
        catch (Exception ex)
        {
            Log.Error("MFG Unlocker " + MfgExperimentalTag + " install failed", ex);
            return Fail("MFG Unlocker " + MfgExperimentalTag + ": " + ex.Message);
        }
    }

    /// <summary>The tag he said yes to, kept in one place so the folder name and the download cannot drift.</summary>
    private const string MfgExperimentalTag = "v1.8.2";

    /// <summary>
    /// MFG-Unlocker through ILION's own engine: it is a catalog mod (mfg-unlocker v1.7.0, marked
    /// stable and recommended for RDNA 3), installed by ILION's recipe with its published SHA-256
    /// and its Intel dependencies, into OptiScaler\plugins\XeMFG. Nothing here re-implements it.
    /// </summary>
    private JsonObject EnsureMfgUnlocker(LibraryGame game, string exeDir)
    {
        try
        {
            if (UnlockerPresent(exeDir))
                return Ok(new JsonObject { ["message"] = "MFG Unlocker already installed." });

            var mod = ModInstaller.Known.FirstOrDefault(m => m.Name.Equals("MFG-Unlocker", StringComparison.OrdinalIgnoreCase));
            if (mod is null) return Fail("This build has no MFG-Unlocker recipe.");

            var roots = Scan(true).Games.Select(g => g.Root).Where(Directory.Exists).ToArray();
            var requests = new[] { new BatchRequest(mod) };

            var installer = new ModInstaller(_engine.Http, _engine.Data, _engine.Operations);
            var result = ModBatch.RunAsync(installer, _engine.Operations, _engine.Updates,
                SetupEngine.GameId(game), exeDir, requests, roots, null, CancellationToken.None).GetAwaiter().GetResult();

            if (UnlockerPresent(exeDir))
                return Ok(new JsonObject { ["message"] = "MFG Unlocker installed through ILION." });

            var error = result.Failed.Length > 0 ? result.Failed[0].Error : "ILION did not finish the install.";
            return Fail("MFG Unlocker: " + error);
        }
        catch (Exception ex)
        {
            Log.Error("MFG Unlocker install failed", ex);
            return Fail("MFG Unlocker: " + ex.Message);
        }
    }

    /// <summary>ILION's own marker for the mod: any MFGUnlocker.asi under the XeMFG plugin folder.</summary>
    private static bool UnlockerPresent(string exeDir)
    {
        try
        {
            var plugins = Path.Combine(exeDir, "OptiScaler", "plugins", "XeMFG");
            return Directory.Exists(plugins)
                   && Directory.EnumerateFiles(plugins, "MFGUnlocker.asi", SearchOption.AllDirectories).Any();
        }
        catch
        {
            return false;
        }
    }

    private static string MessageOf(JsonObject result)
    {
        if (result["ok"]?.GetValue<bool>() != true) return result["error"]?.GetValue<string>() ?? "failed";
        var json = result["json"]?.GetValue<string>();
        if (json is null) return "done";
        try { return JsonNode.Parse(json)?["message"]?.GetValue<string>() ?? "done"; }
        catch { return "done"; }
    }

    /// <summary>Puts back the newest copy of OptiScaler.ini we made, which is the state before the last change.</summary>
    public JsonObject RestoreIniBackup()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game folder is protected, so nothing is written.");

        var backups = IniBackups(exeDir);
        if (backups.Count == 0) return Fail("No earlier OptiScaler.ini was kept for this game.");

        var newest = backups[0];
        try
        {
            var target = Path.Combine(exeDir, "OptiScaler.ini");
            File.Copy(newest, target, true);
            Log.Info("OptiScaler.ini restored from " + Path.GetFileName(newest));
            return Ok(new JsonObject
            {
                ["from"] = Path.GetFileName(newest),
                ["message"] = "Settings from " + Path.GetFileName(newest) + " put back. Restart the game.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("Could not restore OptiScaler.ini", ex);
            return Fail("Could not put it back: " + ex.Message);
        }
    }

    /// <summary>The OptiScaler.ini copies this HUD made, newest first.</summary>
    private static List<string> IniBackups(string exeDir)
    {
        try
        {
            return Directory.EnumerateFiles(exeDir, "OptiScaler.ini.bak-*")
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    // ------------------------------------------------------------------ the OptiScaler that was already here

    /// <summary>Saves the loader, config and OptiScaler folder of an install that is not ILION's.</summary>
    public JsonObject BackupOld()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var detection = OptiScalerDetection.Inspect(exeDir, null);
        if (detection.Binary is null) return Fail("No OptiScaler found in this game folder.");

        try
        {
            var manifest = OldOptiScalerBackup.Create(exeDir, game.Name, detection.Binary, detection.Version);
            if (manifest is null) return Fail("There was nothing to save.");

            return Ok(new JsonObject
            {
                ["id"] = manifest.Id,
                ["files"] = manifest.Files.Count,
                ["message"] = $"Saved {manifest.Files.Count} file(s) of the OptiScaler that was here, as {manifest.Id}.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("Backup of the existing OptiScaler failed", ex);
            return Fail("Could not save it: " + ex.Message);
        }
    }

    public JsonObject RestoreOld(string? id)
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game folder is protected, so nothing is written.");

        var backups = OldOptiScalerBackup.List(game.Name);
        if (backups.Count == 0) return Fail("No backup of an older OptiScaler is saved for this game.");

        var chosen = id is null ? backups[0] : backups.FirstOrDefault(b => b.Id == id) ?? backups[0];

        try
        {
            var restored = OldOptiScalerBackup.Restore(exeDir, chosen.Id);
            return Ok(new JsonObject
            {
                ["id"] = chosen.Id,
                ["files"] = restored.Count,
                ["message"] = $"Put back {restored.Count} file(s) from {chosen.Id}. Restart the game.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("Restore of the old OptiScaler failed", ex);
            return Fail(ex.Message);
        }
    }

    // ------------------------------------------------------------------ restart the game

    /// <summary>
    /// Closes the running game and starts it again, so a freshly written ini, variant or dll is
    /// the one the game loads. Steam games go back through steam://rungameid so Steam's own
    /// overlay and DRM stay intact; anything else is started from its exe.
    ///
    /// This ends the session, so the widget asks for a second press first, and the row says so.
    /// </summary>
    public JsonObject RestartGame()
    {
        var running = GameLocator.Detect(Scan(false));
        if (running is null) return Fail("No game is running. Start it, then press this again.");

        var exe = running.ExePath;
        var dir = running.ExeDir;
        var steam = running.Game.Platform.Equals("Steam", StringComparison.OrdinalIgnoreCase)
                    && uint.TryParse(running.Game.Id, out var appId)
            ? "steam://rungameid/" + running.Game.Id
            : null;

        try
        {
            using (var process = System.Diagnostics.Process.GetProcessById(running.ProcessId))
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(8000)) process.Kill();
                process.WaitForExit(5000);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Could not close the game cleanly: " + ex.Message);
            return Fail("Could not close the game: " + ex.Message);
        }

        try
        {
            Thread.Sleep(1500);

            if (steam is not null)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = steam,
                    UseShellExecute = true,
                });
            }
            else
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = dir,
                    UseShellExecute = true,
                });
            }

            Log.Info("Restarted " + running.Game.Name);
            return Ok(new JsonObject
            {
                ["game"] = running.Game.Name,
                ["message"] = running.Game.Name + " is starting again.",
            });
        }
        catch (Exception ex)
        {
            Log.Error("Could not start the game again", ex);
            return Fail("The game was closed but did not start again: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------ updating the widget itself

    public JsonObject KeyStatus()
    {
        return Ok(new JsonObject
        {
            ["saved"] = CredentialStore.HasToken,
            ["version"] = Updater.InstalledVersion(),
            ["message"] = CredentialStore.HasToken
                ? "A key is saved, which this public repository does not need."
                : "The repository is public, so no key is needed.",
        });
    }

    public JsonObject SaveKey(string? token)
    {
        if (!CredentialStore.Save(token ?? "", out var error))
            return Fail("Could not save the key: " + error);

        return Ok(new JsonObject { ["saved"] = true, ["message"] = "Key saved in Windows Credential Manager, not in the app." });
    }

    /// <summary>
    /// Called when the widget opens. Checks at most once every half hour, only when no game is
    /// running and nothing is being written, and updates itself when the published build is newer.
    /// </summary>
    private void MaybeAutoUpdate(LibraryScan scan, RunningGame? running)
    {
        if (running is not null) return;
        if (_installing || _pendingUpdate is not null) return;
        if (DateTime.UtcNow - _lastUpdateCheck < TimeSpan.FromMinutes(30)) return;

        _lastUpdateCheck = DateTime.UtcNow;

        Task.Run(() =>
        {
            try
            {
                var token = CredentialStore.Read();
                var release = Updater.Latest(token, out var error);
                if (release is null)
                {
                    Log.Info("Auto update check: " + (error ?? "no release"));
                    return;
                }

                var local = Updater.LocalBuild;
                if (local <= 0 || release.Build <= local)
                {
                    Log.Info($"Auto update check: {release.Tag} published, this build is {local}.");
                    return;
                }

                // No game may be running at the moment we start the install either.
                if (GameLocator.Detect(Scan(false)) is not null) return;

                var files = Updater.Download(release, token, out var downloadError);
                if (files.Count == 0)
                {
                    Log.Warn("Auto update download failed: " + downloadError);
                    return;
                }

                Notice?.Invoke(new JsonObject { ["kind"] = "update", ["message"] = $"Updating to {release.Tag}. The widget will close." });
                Updater.InstallInBackground(files, message => Notice?.Invoke(new JsonObject { ["kind"] = "update", ["message"] = message }));
            }
            catch (Exception ex)
            {
                Log.Warn("Auto update check failed: " + ex.Message);
            }
        });
    }

    /// <summary>
    /// Writes the widget's report to the Desktop, with his Windows user name taken out of every
    /// path in it. Nothing is uploaded: the file is his to send or delete.
    /// </summary>
    public JsonObject SaveReport(JsonObject? args)
    {
        var name = args?["name"]?.GetValue<string>();
        var text = args?["text"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(text)) return Fail("There was nothing to put in the report.");

        if (string.IsNullOrWhiteSpace(name)) name = "xax-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '-');

        try
        {
            var cleaned = Redact(text);
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)) desktop = AppPaths.Root;
            var path = Path.Combine(desktop, name);
            File.WriteAllText(path, cleaned);
            Log.Info("Wrote the report to " + path);
            return Ok(new JsonObject { ["path"] = path, ["message"] = "Report saved to " + path });
        }
        catch (Exception ex)
        {
            Log.Warn("Could not write the report: " + ex.Message);
            return Fail("Could not write the report: " + ex.Message);
        }
    }

    /// <summary>Removes the user name from every path in the text: the report leaves this machine.</summary>
    private static string Redact(string text)
    {
        var user = Environment.UserName;
        if (!string.IsNullOrEmpty(user)) text = text.Replace(user, "<user>");
        return System.Text.RegularExpressions.Regex.Replace(text, @"Users\\[^\\]+", @"Users\\<user>");
    }

    public JsonObject UpdateCheck()
    {
        var release = Updater.Latest(CredentialStore.Read(), out var error);
        if (release is null) return Fail(error ?? "Could not reach GitHub.");

        var installed = Updater.InstalledVersion();

        // Compared, not assumed: saying "there is a newer build" when this is the newest one is the
        // kind of small lie that makes the Update tab untrustworthy.
        var installedBuild = Updater.BuildOf(installed);
        var newer = installedBuild <= 0 || release.Build > installedBuild;

        return Ok(new JsonObject
        {
            ["latest"] = release.Tag,
            ["build"] = release.Build,
            ["installed"] = installed,
            ["newer"] = newer,
            ["assets"] = release.Assets.Count,
            ["notes"] = release.Notes,
            ["message"] = newer
                ? "Newest published build is " + release.Tag + " (installed " + installed + ")."
                : "This is the newest build (" + release.Tag + ").",
        });
    }

    public JsonObject UpdateDownload()
    {
        var token = CredentialStore.Read();
        var release = Updater.Latest(token, out var error);
        if (release is null) return Fail(error ?? "Could not reach GitHub.");

        var files = Updater.Download(release, token, out var downloadError);
        if (files.Count == 0) return Fail(downloadError ?? "Nothing was downloaded.");

        _pendingUpdate = files;

        return Ok(new JsonObject
        {
            ["tag"] = release.Tag,
            ["files"] = files.Count,
            ["folder"] = Updater.DownloadFolder,
            ["message"] = $"Downloaded {files.Count} file(s) of {release.Tag}. Press Install update to apply it.",
        });
    }

    public JsonObject UpdateInstall()
    {
        var files = _pendingUpdate;
        if (files is null || files.Count == 0)
        {
            var folder = Updater.DownloadFolder;
            files = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder).Where(f => f.EndsWith(".msix") || f.EndsWith(".appx")).ToList()
                : new List<string>();
        }

        if (files.Count == 0) return Fail("Nothing downloaded yet. Press Check, then Download.");

        var list = files.ToList();
        Updater.InstallInBackground(list, message => Notice?.Invoke(new JsonObject { ["kind"] = "update", ["message"] = message }));
        _pendingUpdate = null;

        return Ok(new JsonObject { ["accepted"] = true, ["message"] = "Installing. The widget will close, then open Game Bar again." });
    }

    // ------------------------------------------------------------------ helpers

    private LibraryGame? CurrentGame(out string? exeDir)
    {
        var scan = Scan(false);
        var running = GameLocator.Detect(scan);
        var game = running?.Game ?? LastGame(scan);
        exeDir = running?.ExeDir ?? (game is null ? null : GuessExeDir(game));
        return game;
    }

    /// <summary>
    /// Which API the game renders with, from ILION's own detector. Defaults to dx12, which is
    /// what almost everything on this device uses, rather than showing no upscaler row at all.
    /// </summary>
    private static string DetectedApi(string? executable)
    {
        if (string.IsNullOrEmpty(executable)) return "dx12";

        try
        {
            var evidence = ApiDetection.InspectGame(executable);
            var best = evidence.FirstOrDefault(e => e.Level == EvidenceLevel.Confirmed)
                       ?? evidence.FirstOrDefault(e => e.Level == EvidenceLevel.Probable);
            return best is null ? "dx12" : best.Name.ToLowerInvariant();
        }
        catch (Exception ex)
        {
            Log.Warn("API detection failed: " + ex.Message);
            return "dx12";
        }
    }

    private static string? GuessExeDir(LibraryGame game)
    {
        if (game.Executable is { Length: > 0 } exe)
        {
            var dir = Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
        }

        return Directory.Exists(game.Root) ? game.Root : null;
    }

    private LibraryScan Scan(bool force)
    {
        if (!force && _scan is not null && DateTime.UtcNow - _scannedAt < TimeSpan.FromSeconds(15)) return _scan;

        try
        {
            _scan = LibraryDiscovery.Scan(WindowsLibraryLocations.DefaultSources());
            _scannedAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            Log.Error("Library scan failed", ex);
            _scan ??= new LibraryScan(Array.Empty<LibraryGame>(), new[] { ex.Message });
        }

        return _scan;
    }

    private static LibraryGame? LastGame(LibraryScan scan)
    {
        try
        {
            if (!File.Exists(AppPaths.StateFile)) return null;
            var id = JsonNode.Parse(File.ReadAllText(AppPaths.StateFile))?["id"]?.GetValue<string>();
            return scan.Games.FirstOrDefault(g => g.Id == id);
        }
        catch
        {
            return null;
        }
    }

    private static void SaveLastGame(LibraryGame game)
    {
        try
        {
            File.WriteAllText(AppPaths.StateFile, new JsonObject { ["id"] = game.Id, ["name"] = game.Name }.ToJsonString());
        }
        catch (Exception ex)
        {
            Log.Warn("Could not save state: " + ex.Message);
        }
    }

    private JsonArray Notes(AntiCheatResult safety, string? installed, IniFile? ini)
    {
        var notes = new JsonArray();
        if (safety.Protected) notes.Add(safety.Problem!);
        else if (!safety.Writable && safety.Problem is not null) notes.Add(safety.Problem);
        if (safety.Found) notes.Add("Anti-cheat present: " + string.Join(", ", safety.Markers) + ". Online play with modified files can get the account banned.");
        if (installed is null) notes.Add("ILION is not installed in this game yet.");
        if (installed is not null && ini is null) notes.Add("ILION is installed but OptiScaler.ini is missing; it will use its defaults.");
        return notes;
    }

    private static JsonArray ToArray(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values) array.Add(value);
        return array;
    }

    // ------------------------------------------------------------------ OptiScaler direct

    /// <summary>
    /// What the widget's own OptiScaler install looks like in this game: files only, plus the pins
    /// it would install. Nothing here is inferred from ILION, because there is no ILION in this path.
    /// </summary>
    public JsonObject EngineStatus()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null || exeDir is null) return Fail("No game selected.");
        return Ok(DirectEngine.Status(exeDir));
    }

    /// <summary>
    /// Installs OptiScaler, MFG Unlocker and cyboman's FSR 4 Lite lossy with no engine in between.
    /// ILION's own path is untouched: nothing here reads or writes ILION's folders, so both can be
    /// compared on the same device until the direct one has been through a game.
    /// </summary>
    public JsonObject EngineInstall(string? proxy, bool lossy)
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");

        var safety = AntiCheat.Scan(exeDir);
        if (safety.Protected) return Fail(safety.Problem ?? "This game folder is protected.");
        if (!safety.Writable) return Fail(safety.Problem ?? "This game folder is not writable.");
        if (safety.Found)
            return Fail("Anti-cheat found in this game (" + string.Join(", ", safety.Markers) +
                        "). The HUD will not modify an anti-cheat protected game.");

        // ILION owns the same files this would replace: one proxy dll, one OptiScaler folder. Two
        // installers in one game folder is how a working setup gets broken, so this refuses instead.
        var ilion = SetupEngine.InstalledIlion(exeDir);
        if (ilion is not null)
            return Fail($"ILION {ilion} is already installed in this game, and the direct install would replace the same files it owns. Use a game with no ILION install, or take ILION out of this one first.");

        var api = DetectedApi(game.Executable);
        var result = DirectEngine.Install(exeDir, game.Name, proxy ?? "dxgi.dll", lossy, api.Contains("vulkan"),
            message => Log.Info(message));
        if (result["ok"]?.GetValue<bool>() != true) return result;

        var ini = ApplyEngineIni(game, exeDir, lossy, api);

        var payload = JsonNode.Parse(result["json"]!.GetValue<string>()) as JsonObject ?? new JsonObject();
        payload["ini"] = ini;
        payload["api"] = api;
        payload["message"] = payload["message"]?.GetValue<string>() + " " +
                             (ini["count"]?.GetValue<int>() > 0
                                 ? $"XAX Mode written ({ini["count"]} keys). Restart the game to apply it."
                                 : "XAX Mode was already on.");
        return Ok(payload);
    }

    /// <summary>
    /// The ini half of a direct install. OptiScaler's own file is placed first, so every key the
    /// one button writes is a key this ini already documents - except the GPU gate, which this
    /// chip needs set and the default leaves on auto.
    /// </summary>
    private JsonObject ApplyEngineIni(LibraryGame game, string exeDir, bool lossy, string api)
    {
        var path = Path.Combine(exeDir, "OptiScaler.ini");
        var ini = IniFile.Load(path);
        if (ini is null) return new JsonObject { ["count"] = 0, ["error"] = "OptiScaler.ini was not placed." };

        var fgInput = HasDlssg(exeDir) ? BestZ1E.DllsgInput : BestZ1E.UpscalerInput;
        var changed = new List<string>();

        foreach (var pair in BestZ1E.Map(fgInput, null))
        {
            var cut = pair.Key.IndexOf('/');
            if (cut <= 0) continue;
            if (ini.Set(pair.Key.Substring(0, cut), pair.Key.Substring(cut + 1), pair.Value, createIfMissing: true))
                changed.Add(pair.Key);
        }

        // Auto picks FSR 4 only on RDNA 4 ("Default (auto) is 0 - FSR4 for RDNA4, FSR3 for the rest"
        // in the ini itself). On this chip FSR 4 runs the INT8 path, which is what 4 asks for, and
        // 1 is the value that crashes RDNA 3. ILION set this from its own GPU detection; here there
        // is no engine, so the widget sets it.
        if (ini.Set(IniSafety.Section, IniSafety.Key, IniSafety.SafeValue, createIfMissing: true))
            changed.Add(IniSafety.Section + "/" + IniSafety.Key);

        // Vulkan is the one case the Z1E recipe is wrong for. MFG Unlocker's own OptiScaler page says
        // that with V1.8.2 or a current nightly a Vulkan game on FGOutput = XeFG generates nothing and
        // shows no error; the documented route there is DLSSG output with the plugin making the frames.
        if (api.Contains("vulkan"))
        {
            if (ini.Set("FrameGen", "FGOutput", "dlssg", createIfMissing: true))
                changed.Add("FrameGen/FGOutput");
            if (ini.Set("FrameGen", "FGNvngxReplacement", "MFGUnlocker", createIfMissing: true))
                changed.Add("FrameGen/FGNvngxReplacement");
        }

        // The variant is a file in this path, not a folder name: cyboman's dll is already in place.
        // Saying so in the ini would be a key ILION invented and OptiScaler ignores.
        if (ini.Has("FSR", "Fsr4SrVariant") && ini.Set("FSR", "Fsr4SrVariant", "", createIfMissing: false))
            changed.Add("FSR/Fsr4SrVariant");

        if (IniSafety.FixUnsafe(ini)) changed.Add(IniSafety.Section + "/" + IniSafety.Key + " (unsafe value corrected)");

        var backup = changed.Count > 0 ? BackupIni(path) : null;
        if (changed.Count > 0) ini.Save(path);

        var store = ProfileFiles.Load(SetupEngine.GameId(game));
        store.Active = "default";
        ProfileFiles.Save(store);
        _logProfile = "Default (best for Z1E)";

        var written = new JsonArray();
        foreach (var key in changed) written.Add(JsonValue.Create(key));

        Log.Info($"OptiScaler direct: XAX Mode written to {game.Name}: {changed.Count} key(s).");

        return new JsonObject
        {
            ["changed"] = written,
            ["count"] = changed.Count,
            ["fgInput"] = fgInput,
            ["fsr4"] = lossy ? DirectEngine.LossyVariant : "optiscaler's own",
            ["backup"] = backup,
        };
    }

    /// <summary>Takes the widget's own OptiScaler install back out of this game, restoring what it replaced.</summary>
    public JsonObject EngineUninstall()
    {
        var game = CurrentGame(out var exeDir);
        if (game is null) return Fail("No game selected.");
        if (exeDir is null) return Fail("No game folder.");
        return DirectEngine.Uninstall(exeDir, game.Name);
    }

    private static JsonObject Ok(JsonObject payload) => new() { ["ok"] = true, ["json"] = payload.ToJsonString() };

    private static JsonObject Fail(string message) => new() { ["ok"] = false, ["error"] = message };

    public void Dispose()
    {
        try { _log.Dispose(); } catch { }
        _http.Dispose();
    }
}
