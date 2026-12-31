using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using IlionHud.Contract;
using IlionHud.Widget.Controls;
using IlionHud.Widget.Services;
using Windows.Data.Json;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace IlionHud.Widget
{
    /// <summary>
    /// The HUD itself. Four tabs, one row per control, every row reachable with the D-pad.
    /// Nothing here decides anything about a game: it asks the host and draws the answer.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private const int TabCount = 6;

        private readonly Dictionary<string, JsonObject> _meta = new Dictionary<string, JsonObject>();
        private readonly List<HudRow> _rows = new List<HudRow>();
        private readonly Dictionary<string, string> _profileNames = new Dictionary<string, string>();

        private bool _busy;
        private string _confirmId;
        private DateTime _confirmUntil = DateTime.MinValue;

        public MainPage()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        // ------------------------------------------------------------------ life

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var core = Window.Current == null ? null : Window.Current.CoreWindow;
            if (core != null) core.KeyDown += OnKeyDown;
            HostBridge.Current.Notice += OnNotice;
            StyleTabs();
            Fire(RefreshAsync);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            var core = Window.Current == null ? null : Window.Current.CoreWindow;
            if (core != null) core.KeyDown -= OnKeyDown;
            HostBridge.Current.Notice -= OnNotice;
        }

        // ------------------------------------------------------------------ controller

        private void OnKeyDown(CoreWindow sender, KeyEventArgs args)
        {
            var handled = true;

            switch (args.VirtualKey)
            {
                case VirtualKey.GamepadDPadUp:
                case VirtualKey.Up:
                    Move(-1);
                    break;
                case VirtualKey.GamepadDPadDown:
                case VirtualKey.Down:
                    Move(1);
                    break;
                case VirtualKey.GamepadDPadLeft:
                case VirtualKey.Left:
                    AdjustFocused(-1);
                    break;
                case VirtualKey.GamepadDPadRight:
                case VirtualKey.Right:
                    AdjustFocused(1);
                    break;
                case VirtualKey.GamepadA:
                case VirtualKey.Enter:
                    PressFocused();
                    break;
                case VirtualKey.GamepadB:
                case VirtualKey.Escape:
                    Back();
                    break;
                case VirtualKey.GamepadX:
                    Fire(RefreshAsync);
                    break;
                case VirtualKey.GamepadY:
                    Fire(VerifyAsync);
                    break;
                // LB and RB belong to Game Bar itself (they scroll its widget strip), so tabs move
                // on the triggers instead.
                case VirtualKey.GamepadLeftTrigger:
                    ShiftTab(-1);
                    break;
                case VirtualKey.GamepadRightTrigger:
                    ShiftTab(1);
                    break;
                default:
                    handled = false;
                    break;
            }

            if (handled) args.Handled = true;
        }

        private void Move(int delta)
        {
            var rows = NavigableRows();
            if (rows.Count == 0) return;

            var index = rows.IndexOf(FocusedRow());
            index = index < 0 ? 0 : Math.Max(0, Math.Min(rows.Count - 1, index + delta));

            var target = rows[index];
            target.Focus(FocusState.Keyboard);
            target.StartBringIntoView();
        }

        private void AdjustFocused(int delta)
        {
            var row = FocusedRow();
            if (row == null) return;
            row.Adjust(delta);
        }

        private void PressFocused()
        {
            var row = FocusedRow();
            if (row == null)
            {
                var rows = NavigableRows();
                if (rows.Count > 0) rows[0].Focus(FocusState.Keyboard);
                return;
            }

            row.Press();
        }

        /// <summary>
        /// Puts the open tab on a filled pill and leaves the rest as plain muted labels, which is how
        /// the design draws the strip. Done here rather than left to a visual state, because a state
        /// that never fires would leave the strip looking like the system's, silently.
        /// </summary>
        private void OnTabChanged(object sender, SelectionChangedEventArgs e)
        {
            StyleTabs();
        }

        private void StyleTabs()
        {
            // Held as Control, not PivotHeaderItem: the C# projection of this SDK does not expose
            // that type, while the XAML compiler and the runtime both know it.
            var items = new List<Control>();
            CollectPivotHeaders(Tabs, items);
            if (items.Count == 0) return;

            var selected = Tabs.SelectedIndex;
            for (var i = 0; i < items.Count; i++)
            {
                var isOpen = i == selected;
                items[i].Background = isOpen ? (Brush)Application.Current.Resources["HudSurfaceBrush"] : null;
                items[i].BorderBrush = isOpen ? (Brush)Application.Current.Resources["HudLineBrush"] : null;
                items[i].Foreground = (Brush)Application.Current.Resources[isOpen ? "HudTextBrush" : "HudMutedBrush"];
            }
        }

        private static void CollectPivotHeaders(DependencyObject root, List<Control> into)
        {
            if (root == null) return;
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                var control = child as Control;
                if (control != null && control.GetType().Name == "PivotHeaderItem") { into.Add(control); continue; }
                CollectPivotHeaders(child, into);
            }
        }

        private void ShiftTab(int delta)
        {
            var index = (Tabs.SelectedIndex + delta + TabCount) % TabCount;
            Tabs.SelectedIndex = index;

            var rows = NavigableRows();
            if (rows.Count > 0)
            {
                rows[0].Focus(FocusState.Keyboard);
                rows[0].StartBringIntoView();
            }
        }

        private void Back()
        {
            if (_confirmId != null)
            {
                _confirmId = null;
                SetStatus("Cancelled.");
                return;
            }

            var widget = App.CurrentWidget;
            if (widget != null)
            {
                widget.Close();
                return;
            }

            ShiftTab(-1);
        }

        private HudRow FocusedRow()
        {
            var focused = FocusManager.GetFocusedElement();
            return focused as HudRow;
        }

        private StackPanel ActivePanel()
        {
            switch (Tabs.SelectedIndex)
            {
                case 0: return PanelUpscale;
                case 1: return PanelFrameGen;
                case 2: return PanelOverlay;
                case 3: return PanelVerify;
                case 4: return PanelSetup;
                default: return PanelUpdate;
            }
        }

        private List<HudRow> NavigableRows()
        {
            var panel = ActivePanel();
            return _rows.Where(r => r.Navigable && ReferenceEquals(r.Parent, panel)).ToList();
        }

        // ------------------------------------------------------------------ data

        private async Task RefreshAsync()
        {
            if (_busy) return;
            SetBusy(true, "Reading this game");

            try
            {
                var status = await HostBridge.Current.CallAsync(Protocol.CmdStatus, null, 25000);
                Render(status);
                if (status.Obj("game", null) != null) await LoadProfilesAsync();
                SetStatus("Ready.");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);

                // The header's default says the host is starting. After a failure that is a lie the
                // screen keeps telling, so it says what actually happened.
                BadgeLine.Text = "Could not read the ILION host's answer";
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private string _lastStatusText = "";

        private void Render(JsonObject status)
        {
            ClearAll();
            try { _lastStatusText = status.Stringify(); } catch { _lastStatusText = ""; }

            var game = status.Obj("game", null);
            if (game == null)
            {
                GameName.Text = "No game found";
                GameMeta.Text = "Start a game, then reopen this widget";
                BadgeLine.Text = "Your libraries were scanned; nothing is running.";
                FactsLine.Visibility = Visibility.Collapsed;
                AddSection(PanelUpscale, "Nothing to configure yet");
                AddPanelInfo(PanelUpscale, "Start the game, then reopen this widget",
                    "This screen configures the game that is running. If one is running now, press X to read it again.");
                // No game means nothing to configure: the update and report rows are the only ones that
                // make sense, and the card above says what to do next.
                Guard(PanelVerify, "the actions", AddActions);
                Guard(PanelUpdate, "the update rows", () => AddUpdate(status));
                return;
            }

            GameName.Text = game.Str("name", "Game");

            var platform = game.Str("platform", "");
            var running = game.Bool("running", false);
            GameMeta.Text = (platform.Length > 0 ? platform : "Game") + (running ? " · running" : " · not running");

            var ilion = status.Obj("ilion", null);
            var installed = ilion != null && ilion.Bool("installed", false);
            var version = ilion == null ? "" : ilion.Str("version", "");
            var binary = ilion == null ? "" : ilion.Str("binary", "");

            if (installed)
            {
                // A version it did not read is not a version: say what is known instead of a gap.
                var named = version.Length > 0 ? "ILION " + version : "ILION installed, version not recorded";
                BadgeLine.Text = named + (binary.Length > 0 ? " · " + binary : "") + " · " + status.Str("gpu", "GPU");
            }
            else
            {
                BadgeLine.Text = "ILION is not installed in this game";
            }

            var safety = status.Obj("safety", null);
            if (safety != null && safety.Bool("antiCheat", false))
                BadgeLine.Text = "Anti-cheat detected · single player only";

            var deck = status.Obj("deck", null);
            if (deck != null)
            {
                var rating = deck.Str("rating", "");
                if (rating.Length > 0) BadgeLine.Text += " · Deck: " + rating;
            }

            // One bad field must not blank a tab: each group is built on its own and says so if it fails.
            Guard(PanelUpscale, "the main rows", () => AddSetup(status));
            Guard(PanelUpscale, "the settings", () => AddSettings(status.Arr("settings", null)));
            Guard(PanelVerify, "the actions", AddActions);
            Guard(PanelUpdate, "the update rows", () => AddUpdate(status));
            Guard(PanelFrameGen, "the frame-generation check", () => AddFrameGen(status));
            Guard(PanelSetup, "the FSR 4 builds", () => AddVariants(status));
            Guard(PanelSetup, "the other OptiScaler", () => AddOldOptiscaler(status));
            Guard(PanelSetup, "the backups", () => AddOldBackups(status));
            Guard(PanelSetup, "the crash record", () => AddCrash(status));
            Guard(PanelSetup, "the game notes", () => AddGameNote(status));
            Guard(PanelSetup, "the MFG Unlocker notes", () => AddMfgNotes(status));
            Guard(PanelSetup, "the FSR 4 row", () => AddFsr4(status));
            Guard(PanelSetup, "the XAX Mode list", () => AddXaxMode(status));
            Guard(PanelVerify, "the pre-flight checks", () => AddPreflight(status));

            // The design's second header line: the facts a choice depends on, side by side.
            var facts = new List<string>();
            var gpu = status.Str("gpu", "");
            if (gpu.Length > 0 && !gpu.Equals("unknown", StringComparison.OrdinalIgnoreCase)) facts.Add(gpu);
            if (deck != null && deck.Str("rating", "").Length > 0) facts.Add("Deck: " + deck.Str("rating", ""));
            var exe = game.Str("exe", "");
            if (exe.Length > 0) facts.Add(exe);
            if (safety != null && safety.Bool("antiCheat", false)) facts.Add("anti-cheat");
            FactsLine.Text = string.Join(" · ", facts);
            FactsLine.Visibility = facts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Builds one group of rows; a failure shows as its own row instead of an empty tab.</summary>
        private void Guard(StackPanel panel, string what, Action build)
        {
            try
            {
                build();
            }
            catch (Exception ex)
            {
                var row = new HudRow { RowId = "guard:" + what, Kind = "info" };
                row.SetTitle("This part could not be read");
                row.SetSub(what + ": " + ex.Message + ". Press X to try again, or send a report from the Update tab.");
                panel.Children.Add(row);
            }
        }

        /// <summary>An explanatory row in a named panel.</summary>
        private void AddPanelInfo(StackPanel panel, string title, string sub)
        {
            var row = new HudRow { RowId = "info:" + title, Kind = "info" };
            row.SetTitle(title);
            row.SetSub(sub);
            panel.Children.Add(row);
        }

        /// <summary>A group label above a set of cards, the way the design separates sections.</summary>
        private void AddSection(StackPanel panel, string label)
        {
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Margin = new Thickness(2, 10, 0, 5),
                Foreground = (Brush)Application.Current.Resources["HudMutedBrush"],
                TextWrapping = TextWrapping.Wrap,
            });
        }

        /// <summary>What frame-generation replacements this game has, and a warning when two would fight.</summary>
        private void AddFrameGen(JsonObject status)
        {
            var fg = status.Obj("frameGen", null);
            if (fg == null) return;

            AddSection(PanelFrameGen, "Frame generation in this game");

            var capability = status.Obj("capability", null);
            if (capability != null)
            {
                var inputsArr = capability.Arr("inputs", null);
                var inputNames = new List<string>();
                if (inputsArr != null)
                {
                    for (uint i = 0; i < inputsArr.Count; i++)
                    {
                        var inputName = inputsArr.GetObjectAt(i).Str("name", "");
                        if (inputName.Length > 0) inputNames.Add(inputName);
                    }
                }

                var capRow = new HudRow { RowId = "fgcap", Kind = "info" };
                capRow.SetTitle("What this game can feed frame gen with");
                capRow.SetSub((inputNames.Count > 0 ? string.Join(" · ", inputNames) + ". " : "") + capability.Str("tierNote", ""));
                if (capability.Str("tier", "") == "A") capRow.SetValue("A");
                PanelFrameGen.Children.Add(capRow);
            }

            var layers = fg.Arr("layers", null);
            var names = new List<string>();
            if (layers != null)
                for (uint i = 0; i < layers.Count; i++)
                {
                    var item = layers.GetObjectAt(i);
                    var name = item.Str("name", "");
                    if (name.Length > 0) names.Add(name);
                }

            var row = new HudRow { RowId = "fgstack", Kind = "info" };
            var warning = fg.Str("warning", "");
            if (names.Count == 0)
            {
                row.SetTitle("No frame-generation replacement installed");
                row.SetSub("XAX Mode installs and selects XeFG through ILION; nothing else is in this game's OptiScaler folder.");
            }
            else if (warning.Length > 0)
            {
                row.SetTitle(names.Count + " frame-generation replacements found");
                row.SetSub(string.Join(" · ", names) + ". " + warning);
                row.SetTone(255, 196, 92);
            }
            else
            {
                row.SetTitle(names[0]);
                row.SetSub("The only frame-generation replacement in this game, so nothing competes with it.");
            }

            PanelFrameGen.Children.Add(row);

            var path = status.Obj("fgPath", null);
            if (path != null)
            {
                var input = path.Str("input", "");
                var output = path.Str("output", "");
                var onPath = path.Bool("onPath", false);

                var pathRow = new HudRow { RowId = "fgpath", Kind = "info" };
                if (onPath)
                {
                    pathRow.SetTitle("On the snappiest path for this chip");
                    pathRow.SetSub("DLSSG through Streamline in, XeFG out. That is what he measured as the snappiest on the Ally, and it is what XAX Mode writes.");
                    pathRow.SetValue("ON");
                }
                else
                {
                    pathRow.SetTitle("Not on the snappiest path");
                    pathRow.SetSub("Set to " + (input.Length > 0 ? input : "auto") + " in, " + (output.Length > 0 ? output : "auto")
                        + " out. On this chip the snappiest is DLSSG through Streamline in, XeFG out, which is what XAX Mode writes.");
                }

                PanelFrameGen.Children.Add(pathRow);
            }

            var latency = status.Obj("latency", null);
            var available = latency == null ? null : latency.Arr("available", null);
            if (available != null && available.Count > 0)
            {
                var outputs = new List<string>();
                for (uint i = 0; i < available.Count; i++)
                {
                    var name = available.GetObjectAt(i).Str("name", "");
                    if (name.Length > 0) outputs.Add(name);
                }

                if (outputs.Count > 0)
                {
                    var row2 = new HudRow { RowId = "latencyops", Kind = "info" };
                    row2.SetTitle("Latency outputs this build offers");
                    row2.SetSub(string.Join(" · ", outputs) + ". Choose one in the rows below; the rest stay on auto, which keeps the game's own Reflex. To see Anti-Lag 2 really working, press Alt+Shift+L in game: its own monitor appears, and the widget cannot press it for you.");
                    PanelFrameGen.Children.Add(row2);
                }
            }
        }

        /// <summary>
        /// The checks the widget cannot make itself, kept next to the actions they belong to, plus the two
        /// memory rules for handhelds. Written as things to check, never as detected facts.
        /// </summary>
        private void AddPreflight(JsonObject status)
        {
            AddSection(PanelVerify, "Before you compare two builds");
            AddPanelInfo(PanelVerify, "Check Adrenalin first",
                "Radeon Chill and an Adrenalin frame cap both fight the widget's limiter, and Chill switches Anti-Lag off. Turn both off in Adrenalin before a run. The widget cannot read driver settings, so this is a check for you, not a detection.");

            var perf = status.Obj("perf", null);
            if (perf != null)
            {
                var adlx = perf.Arr("adlx", null);
                var versions = new List<string>();
                if (adlx != null)
                {
                    for (uint i = 0; i < adlx.Count; i++)
                    {
                        var item = adlx.GetObjectAt(i);
                        var file = item.Str("file", "");
                        var version = item.Str("version", "");
                        if (file.Length > 0) versions.Add(version.Length > 0 ? file + " " + version : file);
                    }
                }

                var perfRow = new HudRow { RowId = "perfadlx", Kind = "info" };
                perfRow.SetTitle(versions.Count > 0 ? "GPU power and FPS: ADLX found" : "GPU power and FPS: no source on this machine");
                perfRow.SetSub((versions.Count > 0 ? string.Join(" · ", versions) + ". " : "") + perf.Str("note", ""));
                PanelVerify.Children.Add(perfRow);
            }

            AddSection(PanelSetup, "Memory and old titles");
            AddPanelInfo(PanelSetup, "UMA budget on a handheld",
                "Start at 6 GB of UMA. Old DX11 titles are fine at 4 GB. Heavy Unreal Engine 5 or Vulkan titles want 6 to 7 GB, and the working range people report is 4 to 7 GB. The widget does not read the game's budget yet, so set it in Armoury Crate and watch for stutter that clears when you raise it.");
            AddPanelInfo(PanelSetup, "DX11 games with no DLSS",
                "FSR 4 and XeFG in those titles need MFG Unlocker's own OptiScaler build, not the stock one. If a DX11 game shows no frame generation at all, that is the reason.");
        }

        /// <summary>The keys one press writes, with the reason for each, from the host's own table.</summary>
        private void AddXaxMode(JsonObject status)
        {
            var mode = status.Obj("xaxMode", null);
            if (mode == null) return;

            var keys = mode.Arr("keys", null);
            if (keys == null || keys.Count == 0) return;

            AddSection(PanelSetup, "What one press of XAX Mode writes");

            for (uint i = 0; i < keys.Count; i++)
            {
                var item = keys.GetObjectAt(i);
                var key = item.Str("key", "");
                if (key.Length == 0) continue;

                var row = new HudRow { RowId = "xaxkey:" + key, Kind = "info" };
                row.SetTitle(key);
                row.SetSub(item.Str("why", ""));
                row.SetValue(item.Str("value", ""));
                PanelSetup.Children.Add(row);
            }
        }

        private void AddSettings(JsonArray settings)
        {
            if (settings == null) return;

            for (uint i = 0; i < settings.Count; i++)
            {
                var item = settings.GetObjectAt(i);
                var id = item.Str("id", "");
                if (id.Length == 0) continue;

                var kind = item.Str("kind", "choice");
                var row = new HudRow { RowId = id, Kind = kind };
                row.SetTitle(item.Str("label", id));
                var sub = item.Str("sub", "");
                var best = item.Str("best", "");
                row.SetSub(best.Length > 0 ? sub + " · Z1E: " + best : sub);
                row.SetValue(item.Str("value", ""));
                row.ShowChevron(kind == "choice" || kind == "number");
                row.Pressed += OnRowPressed;
                row.Adjusted += OnRowAdjusted;

                _meta[id] = item;
                _rows.Add(row);
                PanelFor(id).Children.Add(row);
            }
        }

        private StackPanel PanelFor(string id)
        {
            switch (id)
            {
                case "fg":
                case "fginput":
                case "fgoutput":
                case "fgreplace":
                case "hudfix":
                case "hudlimit":
                case "limit":
                    return PanelFrameGen;
                case "overlay":
                case "fps":
                    return PanelOverlay;
                default:
                    return PanelUpscale;
            }
        }

        private void AddUpdate(JsonObject status)
        {
            AddInfo("Build", BuildLine(status));
            AddAction("act:updatecheck", "Check for updates", "Asks GitHub for the newest build of this repository", PanelUpdate);
            AddAction("act:report", "Report a problem", "Packs the logs, the errors and the last screen into one file on your Desktop, ready to send", PanelUpdate);
            AddAction("act:updatedownload", "Download the newest build", "Package and the Windows pieces it needs", PanelUpdate);
            AddAction("act:updateinstall", "Install update", "The widget closes, Windows installs, then open Game Bar again", PanelUpdate);
        }

        /// <summary>The build answering, and the package that carries this screen. Both are read, never assumed.</summary>
        private static string BuildLine(JsonObject status)
        {
            var host = status.Num("build", 0);
            var package = "";
            try
            {
                var version = Windows.ApplicationModel.Package.Current.Id.Version;
                package = version.Major + "." + version.Minor + "." + version.Build + "." + version.Revision;
            }
            catch
            {
                package = "";
            }

            var line = host > 0 ? "build " + (int)host : "build unknown";
            if (package.Length > 0) line += " · package " + package;
            return line;
        }

        private void AddSetup(JsonObject status)
        {
            // The design keeps the jobs he actually presses on the first tab; the technical groups live
            // further along. Same rows, same handlers, only their home changed.
            AddAction("act:best", "XAX Mode", "Xbox Ally X: the low-wattage Z1E set, with the Unlocker and Lite Lossy. Same resolution, same quality target", PanelUpscale);
            AddAction("act:saveprofile", "Save current settings as a profile", "A new profile starts from the one that is active", PanelUpscale);
            AddAction("act:ziplogs", "Save log bundle", "Zips the log folder to your Desktop", PanelUpscale);
            AddAction("act:addlossy", "Add FSR 4 Lite Lossy", "Downloads the author's build (105 MB), checks its SHA-256, offline games only", PanelUpscale);
            AddAction("act:mfg182", "Add MFG Unlocker 1.8.2 (experimental)",
                "Its author's newest, in its own folder beside the default; XAX Mode keeps installing 1.7.0. His notes ask for an OptiScaler nightly from 22 Nov 2026 and the plugin tab needs 4 Nov; the base ILION ships here is nightly-20261009, so it may load as a variant but its own tab will not appear", PanelUpscale);
            AddAction("act:restart", "Restart the game", "Closes it and starts it again so the new setup loads. Save your progress first", PanelUpscale);

            AddInfo("3X ceiling", "The multiplier is set to 3X. If the in-game menu stops at 2X, this OptiScaler build does not allow more; the MFG Unlocker is what raises it.");
            AddConflicts(status);

            AddInfo("17 W test challengers", "NoExcuse-SR FSR4- Lite and DittoSR: hand-installed, never in a default, only a 17 W test against Lite Lossy.");
        }

        private void AddOldOptiscaler(JsonObject status)
        {
            var old = status.Obj("oldOptiscaler", null);
            if (old == null) return;

            var binary = old.Str("binary", "OptiScaler");
            var version = old.Str("version", "");
            var ini = old.Str("ini", "");

            var ilionVersion = old.Str("ilionVersion", "");

            var text = binary + (version.Length > 0 ? " " + version : "") + " (its own versioning), not ILION.";
            if (ilionVersion.Length > 0)
                text += " XAX installs ILION " + ilionVersion + ", a different build of OptiScaler with ILION's additions.";
            if (ini.Length > 0) text += " Its config: " + ini + ".";
            text += " Nothing changes unless you press Install ILION.";

            AddInfo("OptiScaler already in this game", text);

            AddAction("act:backupold", "Save the OptiScaler that is here", "Its loader, config and folder, before anything changes them", PanelSetup);

        }

        /// <summary>The restore row stays reachable after ILION is installed, when the row above is gone.</summary>
        private void AddOldBackups(JsonObject status)
        {
            var backups = status.Arr("oldBackups", null);
            if (backups == null || backups.Count == 0) return;

            var newest = backups.GetObjectAt(0);
            AddAction("act:restoreold", "Put the saved OptiScaler back",
                newest.Str("when", "") + " · " + newest.Num("files", 0) + " files saved", PanelSetup);
        }

        private void AddFsr4(JsonObject status)
        {
            var fsr = status.Obj("fsr4", null);
            if (fsr == null) return;

            var row = new HudRow { RowId = "info:whatisloaded", Kind = "info" };
            row.SetTitle("What is loaded");
            row.SetSub(fsr.Str("text", ""));
            PanelUpscale.Children.Add(row);
        }

        private void AddGameNote(JsonObject status)
        {
            var note = status.Obj("gameNote", null);
            if (note == null) return;

            AddInfo("What the OptiScaler wiki lists", note.Str("text", "") +
                " (" + note.Str("source", "") + ", read " + note.Str("checked", "") + ")");
        }

        private void AddMfgNotes(JsonObject status)
        {
            var notes = status.Arr("mfgNotes", null);
            if (notes == null) return;

            for (uint i = 0; i < notes.Count; i++)
            {
                var note = notes.GetObjectAt(i);
                AddInfo("MFG Unlocker known issue", note.Str("text", "") +
                    " (" + note.Str("source", "") + ", read " + note.Str("checked", "") + ")");
            }
        }

        private void AddCrash(JsonObject status)
        {
            var crash = status.Obj("crash", null);
            if (crash == null) return;

            AddInfo("Crash recorded", crash.Str("summary", "") +
                " That is where Windows says the fault was, which is not the same as the cause.");

            var backups = status.Arr("iniBackups", null);
            if (backups != null && backups.Count > 0)
                AddAction("act:restoreini", "Put back the settings from before the crash",
                    backups.GetStringAt(0), PanelSetup);
        }

        private void AddVariants(JsonObject status)
        {
            var variants = status.Arr("variants", null);

            var names = new List<string>();
            if (variants != null)
                for (uint i = 0; i < variants.Count; i++)
                {
                    var name = variants.GetObjectAt(i).Str("name", "");
                    if (name.Length > 0) names.Add(name);
                }

            AddInfo("FSR 4 builds in this game", names.Count == 0
                ? "None yet. Install ILION, or drop a build into ILION\\Escaladores\\FSR4."
                : string.Join(", ", names));
        }

        /// <summary>Warn only. Names what else on this machine can fight the setup, and says so plainly.</summary>
        private void AddConflicts(JsonObject status)
        {
            var conflicts = status.Arr("conflicts", null);
            if (conflicts == null) return;

            if (conflicts.Count == 0)
            {
                AddInfo("Other things that can fight this", "Nothing found: no overlay, limiter or second proxy DLL beside the game.");
                return;
            }

            var lines = new List<string>();
            foreach (var item in conflicts)
            {
                // The widget project is C# 7.3, so no pattern syntax here.
                var entry = item as JsonObject;
                if (entry == null) continue;
                lines.Add(entry.Str("what", "") + ": " + entry.Str("why", ""));
            }

            AddInfo("Other things that can fight this", string.Join(" · ", lines) + ". Warn only: nothing here is changed.");
        }

        private void AddInfo(string title, string sub)
        {
            var row = new HudRow { RowId = "info:" + title, Kind = "info" };
            row.SetTitle(title);
            row.SetSub(sub);
            _rows.Add(row);
            PanelSetup.Children.Add(row);
        }

        private async Task LoadProfilesAsync()
        {
            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdProfiles, null, 15000);
                var profiles = result.Arr("profiles", null);
                if (profiles == null) return;

                var insertAt = 1;
                for (uint i = 0; i < profiles.Count; i++)
                {
                    var item = profiles.GetObjectAt(i);
                    var id = item.Str("id", "");
                    var name = item.Str("name", "");
                    if (id.Length == 0) continue;

                    var active = item.Bool("active", false);
                    var row = new HudRow { RowId = "prof:" + id, Kind = "action" };
                    row.SetTitle(name);
                    row.SetSub(active ? "Active now" : "Press A to apply, restart the game after");
                    row.SetValue(active ? "ON" : "A");
                    row.SetActive(active);
                    row.Pressed += OnRowPressed;

                    _profileNames[id] = name;
                    _rows.Add(row);
                    PanelUpscale.Children.Insert(Math.Min(insertAt++, PanelUpscale.Children.Count), row);
                }
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }

        private void AddActions()
        {
            AddAction("act:verify", "Verify & repair", "Compare every file with the ILION base", PanelVerify);
            AddAction("act:install", "Install ILION", "Engine and base, verified by SHA-256", PanelVerify);
            AddAction("act:rollback", "Undo last change", "Put back what ILION Setup replaced", PanelVerify);
            AddAction("act:modversions", "Check mod versions", "Asks GitHub for the newest release of every mod this game has", PanelSetup);
            AddAction("act:noexcuse", "Add NoExcuse-FG (experimental)",
                "Only for DX11 games with no frame generation at all, where XeSS cannot hook. It ghosts on hands and fast objects, and Defender flags its installer; its author's release is downloaded, never shipped here", PanelSetup);
            AddAction("act:uninstall", "Remove ILION from this game", "Undoes every change ILION Setup recorded here, newest first. Anything it cannot prove it wrote is left alone", PanelVerify);
            AddAction("act:log", "Open log folder", "What the host did, newest first", PanelVerify);
            AddAction("act:refresh", "Refresh", "Read the game again", PanelVerify);
            AddAction("act:optistatus", "What the direct install has",
                "OptiScaler, MFG Unlocker and FSR 4 put here by the widget itself, with no ILION in between", PanelVerify);
            AddAction("act:optiinstall", "Install OptiScaler directly",
                "Nightly-20261231, MFG Unlocker 1.8.2 and FSR 4 Lite Lossy, every file checked by SHA-256. About 225 MB in this game folder", PanelVerify);
            AddAction("act:optiuninstall", "Remove the direct install",
                "Takes back exactly what the widget put here, and puts back what it replaced", PanelVerify);
        }

        private void AddAction(string id, string title, string sub, Panel panel)
        {
            var row = new HudRow { RowId = id, Kind = "action" };
            row.SetTitle(title);
            row.SetSub(sub);
            row.SetValue("A");
            row.Pressed += OnRowPressed;
            _rows.Add(row);
            panel.Children.Add(row);
        }

        // ------------------------------------------------------------------ interaction

        private void OnRowPressed(object sender, EventArgs e)
        {
            var row = sender as HudRow;
            if (row == null) return;

            if (row.RowId.StartsWith("act:", StringComparison.Ordinal))
            {
                RunAction(row.RowId.Substring(4));
                return;
            }

            if (row.RowId.StartsWith("prof:", StringComparison.Ordinal))
            {
                var id = row.RowId.Substring(5);
                var name = _profileNames.ContainsKey(id) ? _profileNames[id] : "this profile";
                Confirm("profile " + name, () => ApplyProfileAsync(id, name));
                return;
            }

            Cycle(row, 1);
        }

        private void OnRowAdjusted(object sender, int delta)
        {
            var row = sender as HudRow;
            if (row == null || row.RowId.StartsWith("act:", StringComparison.Ordinal)) return;
            Cycle(row, delta);
        }

        private void Cycle(HudRow row, int delta)
        {
            JsonObject meta;
            if (!_meta.TryGetValue(row.RowId, out meta)) return;

            var kind = meta.Str("kind", "choice");
            var current = meta.Str("value", "");
            string next;

            if (kind == "number")
            {
                double value;
                if (!double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) value = 0;

                var step = meta.Num("step", 1);
                var min = meta.Num("min", 0);
                var max = meta.Num("max", 100);
                value = Math.Min(max, Math.Max(min, value + delta * step));
                next = value.ToString("0.###", CultureInfo.InvariantCulture);
            }
            else
            {
                var options = new List<string>();
                var array = meta.Arr("options", null);
                if (array != null)
                    for (uint i = 0; i < array.Count; i++) options.Add(array.GetStringAt(i));

                if (options.Count == 0) options.AddRange(new[] { "auto", "true", "false" });

                var index = options.FindIndex(o => string.Equals(o, current, StringComparison.OrdinalIgnoreCase));
                next = options[((index < 0 ? 0 : index) + delta + options.Count * 2) % options.Count];
            }

            Fire(() => SetSettingAsync(row, next));
        }

        private async Task SetSettingAsync(HudRow row, string value)
        {
            row.SetValue(value);
            SetStatus("Saving…");

            try
            {
                var payload = new JsonObject();
                payload.SetNamedValue("id", JsonValue.CreateStringValue(row.RowId));
                payload.SetNamedValue("value", JsonValue.CreateStringValue(value));

                var result = await HostBridge.Current.CallAsync(Protocol.CmdSetSetting, payload, 15000);
                var changed = result.Bool("changed", false);
                var restart = result.Bool("restart", false);

                JsonObject meta;
                if (_meta.TryGetValue(row.RowId, out meta))
                    meta.SetNamedValue("value", JsonValue.CreateStringValue(value));

                SetStatus(!changed ? "Already set." : restart ? "Saved. Restart the game to apply." : "Saved.");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }

        private void RunAction(string name)
        {
            switch (name)
            {
                case "verify":
                    Fire(VerifyAsync);
                    break;
                case "install":
                    Confirm("install", InstallAsync);
                    break;
                case "rollback":
                    Confirm("rollback", RollbackAsync);
                    break;
                case "noexcuse":
                    Confirm("add NoExcuse-FG to this game", NoExcuseAsync);
                    break;
                case "modversions":
                    ModVersionsAsync();
                    break;
                case "uninstall":
                    Confirm("remove ILION from this game", UninstallAsync);
                    break;
                case "log":
                    Fire(OpenLogsAsync);
                    break;
                case "refresh":
                    Fire(RefreshAsync);
                    break;
                case "optistatus":
                    Fire(OptiStatusAsync);
                    break;
                case "optiinstall":
                    Confirm("install OptiScaler directly in this game", OptiInstallAsync);
                    break;
                case "optiuninstall":
                    Confirm("remove the widget's own OptiScaler install", OptiUninstallAsync);
                    break;
                case "best":
                    Confirm("turn on XAX Mode", ApplyBestAsync);
                    break;
                case "saveprofile":
                    Fire(SaveProfileAsync);
                    break;
                case "ziplogs":
                    Fire(ZipLogsAsync);
                    break;
                case "addlossy":
                    Confirm("download and install FSR 4 Lite Lossy", AddLossyAsync);
                    break;
                case "mfg182":
                    Confirm("add MFG Unlocker 1.8.2 as an experimental variant", MfgVariantAsync);
                    break;
                case "restart":
                    Confirm("restart the game", RestartAsync);
                    break;
                case "backupold":
                    Fire(BackupOldAsync);
                    break;
                case "restoreold":
                    Confirm("put the saved OptiScaler back", RestoreOldAsync);
                    break;
                case "restoreini":
                    Confirm("put back the settings from before the crash", RestoreIniAsync);
                    break;
                case "updatecheck":
                    Fire(UpdateCheckAsync);
                    break;
                case "report":
                    Fire(ReportAsync);
                    break;
                case "updatedownload":
                    Fire(UpdateDownloadAsync);
                    break;
                case "updateinstall":
                    Confirm("install the update and close the widget", UpdateInstallAsync);
                    break;
            }
        }

        /// <summary>Install and rollback change files, so they need a second press inside 8 seconds.</summary>
        private void Confirm(string id, Func<Task> action)
        {
            if (_confirmId == id && DateTime.UtcNow < _confirmUntil)
            {
                _confirmId = null;
                Fire(action);
                return;
            }

            _confirmId = id;
            _confirmUntil = DateTime.UtcNow.AddSeconds(8);
            SetStatus("Press A again within 8 seconds to confirm: " + id);
        }

        // ------------------------------------------------------------------ actions

        private async Task VerifyAsync()
        {
            if (_busy) return;
            SetBusy(true, "Checking files");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdVerify, null, 120000);
                ShowVerify(result);
                SetStatus(result.Str("summary", "Done."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private void ShowVerify(JsonObject result)
        {
            var items = result.Arr("items", null);
            if (items == null) return;

            for (uint i = 0; i < items.Count; i++)
            {
                var item = items.GetObjectAt(i);
                var state = item.Str("state", "Info");

                var row = new HudRow { RowId = "v:" + i, Kind = "info" };
                row.SetTitle(item.Str("what", ""));
                row.SetSub(item.Str("area", "") + " · " + item.Str("detail", ""));
                row.SetValue(state);
                row.SetTone(state == "Ok" ? (byte)123 : state == "Warn" ? (byte)232 : (byte)235,
                            state == "Ok" ? (byte)224 : state == "Warn" ? (byte)196 : (byte)96,
                            state == "Ok" ? (byte)123 : state == "Warn" ? (byte)96 : (byte)96);

                _rows.Insert(0, row);
                PanelVerify.Children.Insert(0, row);
            }
        }

        private async Task InstallAsync()
        {
            if (_busy) return;
            SetBusy(true, "Starting the install");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdInstall, null, 60000);
                SetStatus(result.Str("message", "Installing."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        /// <summary>
        /// Asks the host which catalog mods this game has and what each repository calls its newest
        /// release. Read-only: nothing is downloaded or written, and a repository that cannot be reached
        /// says so on its own row.
        /// </summary>
        /// <summary>
        /// NoExcuse-FG, the last resort for a DX11 game with no frame generation at all. The host installs
        /// it from its author's release and says whether the one-time shader cache exists; it never claims
        /// the job is done while the cache is missing, because frame generation will not start until it is.
        /// </summary>
        private async Task NoExcuseAsync()
        {
            if (_busy) return;
            SetBusy(true, "Downloading NoExcuse-FG");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdAddNoExcuse, null, 600000);
                SetStatus(result.Str("message", "Installed."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task OptiStatusAsync()
        {
            if (_busy) return;
            SetBusy(true, "Reading the direct install");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdOptiStatus, null, 60000);
                ShowEngineStatus(result);
                SetStatus(result.Bool("installed", false)
                    ? "OptiScaler is here, put by the widget itself."
                    : "Nothing of the widget's own install is in this game yet.");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private void ShowEngineStatus(JsonObject status)
        {
            for (var i = PanelVerify.Children.Count - 1; i >= 0; i--)
                if (PanelVerify.Children[i] is HudRow old && old.RowId.StartsWith("opti:", StringComparison.Ordinal))
                    PanelVerify.Children.RemoveAt(i);

            var pinned = status.Obj("pinned", null);

            AddSection(PanelVerify, "The widget's own OptiScaler install");

            var rows = new List<(string Id, string Title, string Value)>
            {
                ("opti:engine", "OptiScaler", status.Bool("installed", false)
                    ? "Installed as " + status.Str("proxy", "?") + (status.Str("optiscalerVersion").Length > 0 ? ", " + status.Str("optiscalerVersion") : "")
                    : "Not installed here"),
                ("opti:fsr4", "FSR 4 build", status.Str("fsr4", "missing")),
                ("opti:plugin", "MFG Unlocker", status.Bool("frameGenPlugin", false) ? "Plugin in place" : "Not placed"),
                ("opti:ini", "OptiScaler.ini", status.Bool("ini", false) ? "Here" : "Missing"),
            };

            if (pinned != null)
                rows.Add(("opti:pins", "Pinned by this build",
                    pinned.Str("optiscaler", "?") + ", MFG Unlocker " + pinned.Str("mfgUnlocker", "?") + ", FSR 4 " + pinned.Str("fsr4", "?")));

            // What OptiScaler's own log says, so a first run does not need a log hunt to answer
            // "did FSR 4 actually start here".
            var log = status.Obj("log", null);
            if (log != null && log.Bool("present", false))
            {
                var upscaler = log.Str("fsrContext", "");
                if (upscaler.Length == 0) upscaler = log.Str("upscalerSupport", "");
                if (upscaler.Length == 0) upscaler = "Not in the log yet";

                var plugin = log.Str("plugin", "");
                rows.Add(("opti:logfsr", "FSR 4, from OptiScaler.log", upscaler));
                rows.Add(("opti:logplugin", "Plugin, from OptiScaler.log",
                    plugin.Length > 0 ? plugin : "MFG Unlocker is not mentioned in the log"));
                rows.Add(("opti:logerr", "Log errors", log.Num("errors", 0).ToString("0")));
            }
            else
            {
                rows.Add(("opti:logfsr", "FSR 4, from OptiScaler.log", "No log yet: start the game once with the install in place"));
            }

            foreach (var (id, title, value) in rows)
            {
                var row = new HudRow { RowId = id, Kind = "info" };
                row.SetTitle(title);
                row.SetValue(value);
                PanelVerify.Children.Add(row);
            }
        }

        private async Task OptiInstallAsync()
        {
            if (_busy) return;
            SetBusy(true, "Installing OptiScaler directly");

            try
            {
                var payload = new JsonObject();
                payload.SetNamedValue("lossy", JsonValue.CreateBooleanValue(true));
                var result = await HostBridge.Current.CallAsync(Protocol.CmdOptiInstall, payload, 900000);
                SetStatus(result.Str("message", "Installed."));
                await OptiStatusAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task OptiUninstallAsync()
        {
            if (_busy) return;
            SetBusy(true, "Removing the direct install");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdOptiUninstall, null, 120000);
                SetStatus(result.Str("message", "Removed."));
                await OptiStatusAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task ModVersionsAsync()
        {
            if (_busy) return;
            SetBusy(true, "Asking GitHub about this game's mods");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdModVersions, null, 90000);
                var mods = result.Arr("mods", null);
                if (mods == null)
                {
                    SetStatus("The host did not return a mod list.");
                    return;
                }

                for (var i = PanelSetup.Children.Count - 1; i >= 0; i--)
                    if (PanelSetup.Children[i] is HudRow existing && existing.RowId.StartsWith("modver:", StringComparison.Ordinal))
                        PanelSetup.Children.RemoveAt(i);

                if (mods.Count == 0)
                {
                    SetStatus("No catalog mod is installed in this game.");
                    return;
                }

                AddSection(PanelSetup, "Mod versions in this game");

                for (uint i = 0; i < mods.Count; i++)
                {
                    var item = mods.GetObjectAt(i);
                    var name = item.Str("name", "mod");
                    var installed = item.Str("installed", "");
                    var latest = item.Str("latest", "");
                    var error = item.Str("error", "");

                    var row = new HudRow { RowId = "modver:" + name, Kind = "info" };
                    row.SetTitle(name);

                    if (error.Length > 0)
                    {
                        row.SetSub("Could not ask GitHub: " + error);
                    }
                    else if (latest.Length == 0)
                    {
                        row.SetSub("Installed. GitHub did not name a release.");
                    }
                    else if (installed.Length == 0)
                    {
                        row.SetSub("Newest release is " + latest + ". The installed version is not written in a file this screen can read.");
                    }
                    else if (installed.Equals(latest, StringComparison.OrdinalIgnoreCase))
                    {
                        row.SetSub("Installed " + installed + ", the newest release.");
                        row.SetValue("current");
                        row.SetTone(123, 224, 123);
                    }
                    else
                    {
                        row.SetSub("Installed " + installed + ", newest release is " + latest + ".");
                        row.SetValue("newer exists");
                        row.SetTone(255, 196, 92);
                    }

                    PanelSetup.Children.Add(row);
                }

                SetStatus("Mod versions read from GitHub. Nothing was downloaded or changed.");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task UninstallAsync()
        {
            if (_busy) return;
            SetBusy(true, "Removing ILION from this game");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdUninstall, null, 300000);
                SetStatus(result.GetNamedString("message", "Done."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task RollbackAsync()
        {
            if (_busy) return;
            SetBusy(true, "Undoing");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdRollback, null, 120000);
                SetStatus(result.Str("message", "Done."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task ApplyBestAsync()
        {
            if (_busy) return;
            SetBusy(true, "Turning on XAX Mode (downloads on the first run)");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdApplyBest, null, 600000);
                var message = result.Str("message", "Done.");

                var extras = result.Arr("extras", null);
                if (extras != null)
                    for (uint i = 0; i < extras.Count; i++)
                    {
                        var line = extras.GetStringAt(i);
                        if (line.Length > 0) message += " " + line;
                    }
                var missing = result.Arr("missingDlls", null);
                if (missing != null && missing.Count > 0)
                {
                    var names = new List<string>();
                    for (uint i = 0; i < missing.Count; i++) names.Add(missing.GetStringAt(i));
                    message += " Missing for XeFG: " + string.Join(", ", names) + ".";
                }

                SetStatus(message);
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task SaveProfileAsync()
        {
            if (_busy) return;
            SetBusy(true, "Saving the profile");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdSaveProfile, null, 15000);
                SetStatus(result.Str("message", "Saved."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task ApplyProfileAsync(string id, string name)
        {
            if (_busy) return;
            SetBusy(true, "Applying " + name);

            try
            {
                var payload = new JsonObject();
                payload.SetNamedValue("id", JsonValue.CreateStringValue(id));
                var result = await HostBridge.Current.CallAsync(Protocol.CmdApplyProfile, payload, 30000);
                SetStatus(result.Str("message", "Applied."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task MfgVariantAsync()
        {
            if (_busy) return;
            SetBusy(true, "Downloading MFG Unlocker 1.8.2");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdMfgVariant, null, 600000);
                SetStatus(result.Str("message", "Installed."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task AddLossyAsync()
        {
            if (_busy) return;
            SetBusy(true, "Downloading Lite Lossy");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdAddLossy, null, 600000);
                SetStatus(result.Str("message", "Installed."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task UpdateCheckAsync()
        {
            if (_busy) return;
            SetBusy(true, "Asking GitHub");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdUpdateCheck, null, 30000);

                // What changed in the new build, in the words of whoever built it, so he knows what
                // to try instead of guessing.
                var tag = result.Str("latest", "");
                var notes = result.Str("notes", "");
                if (!string.IsNullOrWhiteSpace(notes))
                    AddInfo("What changed in " + tag, notes.Trim());
                SetStatus(result.Str("message", "Checked."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task UpdateDownloadAsync()
        {
            if (_busy) return;
            SetBusy(true, "Downloading the update");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdUpdateDownload, null, 600000);
                SetStatus(result.Str("message", "Downloaded."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task UpdateInstallAsync()
        {
            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdUpdateInstall, null, 30000);
                SetStatus(result.Str("message", "Installing."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }

        private async Task RestoreIniAsync()
        {
            if (_busy) return;
            SetBusy(true, "Putting the settings back");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdRestoreIni, null, 30000);
                SetStatus(result.Str("message", "Put back."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task BackupOldAsync()
        {
            if (_busy) return;
            SetBusy(true, "Saving the OptiScaler that is here");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdBackupOld, null, 120000);
                SetStatus(result.Str("message", "Saved."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task RestoreOldAsync()
        {
            if (_busy) return;
            SetBusy(true, "Putting it back");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdRestoreOld, null, 120000);
                SetStatus(result.Str("message", "Restored."));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task RestartAsync()
        {
            if (_busy) return;
            SetBusy(true, "Restarting the game");

            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdRestart, null, 60000);
                SetStatus(result.Str("message", "Restarted."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task ZipLogsAsync()
        {
            try
            {
                var result = await HostBridge.Current.CallAsync(Protocol.CmdZipLogs, null, 30000);
                SetStatus(result.Str("message", "Log bundle saved."));
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }

        private async Task OpenLogsAsync()
        {
            try
            {
                await HostBridge.Current.CallAsync(Protocol.CmdOpenLogFolder, null, 10000);
                SetStatus("Opened the log folder.");
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }

        private void OnNotice(JsonObject notice)
        {
            // The host pushes this from its own thread. Every line of it touches the screen, so all of
            // it moves to the UI thread, not just the part that used to.
            var dispatcher = Window.Current == null ? null : Window.Current.Dispatcher;
            if (dispatcher == null) return;

            var ignored = dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                var kind = notice.Str("kind", "");
                if (kind == "update")
                {
                    SetStatus(notice.Str("message", ""));
                    return;
                }

                if (kind != "install") return;

                var ok = notice.Bool("ok", false);
                var message = notice.Str("message", "");
                SetStatus(ok ? message : "Install failed: " + message);
                if (ok) Fire(RefreshAsync);
            });
        }

        // ------------------------------------------------------------------ chrome

        private void ClearAll()
        {
            _rows.Clear();
            _meta.Clear();
            PanelUpscale.Children.Clear();
            PanelFrameGen.Children.Clear();
            PanelOverlay.Children.Clear();
            PanelVerify.Children.Clear();
            PanelSetup.Children.Clear();
            PanelUpdate.Children.Clear();
            _profileNames.Clear();
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            Busy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (message != null) BusyText.Text = message;
        }

        private void SetStatus(string message)
        {
            StatusLine.Text = string.IsNullOrEmpty(message) ? "" : message;
            WriteLog(message);

            // If the host never answered, its own last line is the only real evidence on this machine.
            if (!string.IsNullOrEmpty(message) && message.IndexOf("host did not start", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var hostSaid = LastHostLogLine();
                if (hostSaid.Length > 0) StatusLine.Text = message + " Host log: " + hostSaid;
            }
        }

        /// <summary>
        /// What is sitting in the folder the widget and the host share: a request with no answer means
        /// the host never read it, and an answer with no request means the host read it too late.
        /// </summary>
        private static string BridgeListing()
        {
            try
            {
                var folder = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "bridge");
                if (!System.IO.Directory.Exists(folder)) return "(no bridge folder)";

                var lines = new System.Text.StringBuilder();
                foreach (var path in System.IO.Directory.GetFiles(folder))
                {
                    var info = new System.IO.FileInfo(path);
                    lines.AppendLine(info.Name + " " + info.Length + " bytes " + info.LastWriteTime.ToString("HH:mm:ss.fff"));
                }

                var listing = lines.ToString();
                return listing.Length == 0 ? "(empty)" : listing;
            }
            catch (Exception ex)
            {
                return "(could not list: " + ex.Message + ")";
            }
        }

        /// <summary>
        /// One file with everything needed to fix a bug: versions, both logs, the launcher error, the
        /// host markers, the bridge folder and the last status the widget drew. The host writes it to the Desktop when it is alive; when
        /// it is not, the widget writes it into its own folder and says where, because a report that
        /// needs the broken part to work is no report at all.
        /// </summary>
        private async Task ReportAsync()
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine("Xbox Ally X report");
            try
            {
                var v = Windows.ApplicationModel.Package.Current.Id.Version;
                text.AppendLine("version " + v.Major + "." + v.Minor + "." + v.Build + "." + v.Revision);
            }
            catch { text.AppendLine("version unknown"); }
            text.AppendLine("written " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            text.AppendLine();
            text.AppendLine("--- widget.log ---");
            text.AppendLine(ReadLocal("widget.log"));
            text.AppendLine("--- host.log ---");
            text.AppendLine(ReadLocal("host.log"));
            text.AppendLine("--- host started ---");
            text.AppendLine(ReadLocal("host.started"));
            text.AppendLine("--- host ready ---");
            text.AppendLine(ReadLocal("host.ready"));
            text.AppendLine("--- host heartbeat ---");
            text.AppendLine(ReadLocal("host.alive"));
            text.AppendLine("--- bridge folder ---");
            text.AppendLine(BridgeListing());
            text.AppendLine("--- launcher ---");
            text.AppendLine(HostBridge.Current.LastStartError);
            text.AppendLine("--- last screen ---");
            text.AppendLine(_lastStatusText);

            var name = "xax-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            var body = RedactUser(text.ToString());

            if (HostBridge.Current.Connected)
            {
                try
                {
                    var payload = new JsonObject();
                    payload["name"] = JsonValue.CreateStringValue(name);
                    payload["text"] = JsonValue.CreateStringValue(body);
                    var result = await HostBridge.Current.CallAsync(Protocol.CmdSaveReport, payload, 15000);
                    SetStatus(result.Str("message", "Report saved."));
                    return;
                }
                catch (Exception ex)
                {
                    SetStatus("The host could not save the report: " + ex.Message);
                }
            }

            try
            {
                var path = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, name);
                System.IO.File.WriteAllText(path, body);
                SetStatus("Report saved where the widget can write it: " + path);
            }
            catch (Exception ex)
            {
                SetStatus("Could not write the report: " + ex.Message);
            }
        }

        private static string ReadLocal(string name)
        {
            try
            {
                var path = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, name);
                if (!System.IO.File.Exists(path)) return "(no " + name + ")";
                var text = System.IO.File.ReadAllText(path);
                return text.Length > 60000 ? text.Substring(text.Length - 60000) : text;
            }
            catch (Exception ex)
            {
                return "(could not read " + name + ": " + ex.Message + ")";
            }
        }

        /// <summary>The report leaves this machine, so the Windows user name comes out of it.</summary>
        private static string RedactUser(string text)
        {
            try
            {
                return System.Text.RegularExpressions.Regex.Replace(text, @"Users\\[^\\]+", @"Users\\<user>");
            }
            catch
            {
                return text;
            }
        }

        /// <summary>The last line the host wrote into the package's folder, if there is one.</summary>
        private static string LastHostLogLine()
        {
            try
            {
                var path = System.IO.Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "host.log");
                if (!System.IO.File.Exists(path)) return "";
                var lines = System.IO.File.ReadAllLines(path);
                for (var i = lines.Length - 1; i >= 0 && i > lines.Length - 6; i--)
                    if (!string.IsNullOrWhiteSpace(lines[i])) return lines[i].Trim();
            }
            catch
            {
                // No log is not an error of its own.
            }
            return "";
        }

        /// <summary>
        /// Every status line also goes to a file, because a Game Bar widget cannot be screenshotted
        /// from inside a game by whoever is helping. Path: the package's LocalState folder.
        /// </summary>
        private static void WriteLog(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            try
            {
                var folder = Windows.Storage.ApplicationData.Current.LocalFolder.Path;
                System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "widget.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch
            {
                // A log that fails must never break the thing it is logging.
            }
        }

        /// <summary>Runs an async action without ever letting an exception escape as unhandled.</summary>
        private async void Fire(Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
            }
        }
    }
}
