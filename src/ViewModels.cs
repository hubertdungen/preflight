using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Preflight.Core;

namespace Preflight
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return false;
            field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }
        protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class Command : ICommand
    {
        private readonly Action _run;
        public Command(Action run) { _run = run; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object p) => true;
        public void Execute(object p) => _run();
    }

    /// <summary>Theme colours for things built in code (they are rebuilt when the theme changes).</summary>
    public static class Palette
    {
        public static Brush Res(string key) => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
        public static Brush Good => Res("Good");
        public static Brush Warn => Res("Warn");
        public static Brush Bad => Res("Bad");
        public static Brush Info => Res("Info");
        public static Brush Muted => Res("Muted");
        public static Brush Coral => Res("Coral");
    }

    public sealed class CheckVM
    {
        public string Glyph { get; set; }
        public string Text { get; set; }
        private string _detail;
        /// <summary>In demo recordings the Steam account number in userdata paths is hidden.</summary>
        public string Detail
        {
            get => _detail;
            set => _detail = MainWindow.DemoGame == null || value == null ? value
                           : System.Text.RegularExpressions.Regex.Replace(value, @"(?i)(userdata\\)\d+", "$1…");
        }
        public bool HasDetail => !string.IsNullOrEmpty(Detail);
        public Brush Color { get; set; }
        public Brush Soft { get; set; }
        public string ActionLabel { get; set; }
        public ICommand Action { get; set; }
        public bool HasAction => Action != null;
        public bool RowClicks { get; set; }                          // clicking anywhere on the row runs Action (lists, details)
        public ICommand RowAction => RowClicks ? Action : null;
        public bool HasRowAction => RowAction != null;

        private static CheckVM Make(string glyph, string t, string key) =>
            new CheckVM { Glyph = glyph, Text = t, Color = Palette.Res(key), Soft = Palette.Res(key + "Soft") };
        public static CheckVM Ok(string t) => Make("", t, "Good");
        public static CheckVM Warn(string t) => Make("", t, "Warn");
        public static CheckVM Bad(string t) => Make("", t, "Bad");
        public static CheckVM Note(string t) => Make("", t, "Info");
        public CheckVM With(string label, Action a) { ActionLabel = label; Action = new Command(a); return this; }
        public CheckVM Clickable() { RowClicks = true; return this; }
        public CheckVM More(string detail) { Detail = detail; return this; }
    }

    public sealed class ActionVM
    {
        public string Label { get; set; }
        public string Glyph { get; set; }
        public string Tip { get; set; }
        public bool Primary { get; set; }
        public bool Secondary => !Primary;
        public ICommand Command { get; set; }
        public ActionVM(string glyph, string label, string tip, Action run, bool primary = false) { Glyph = glyph; Label = label; Tip = tip; Command = new Command(run); Primary = primary; }
    }

    public sealed class ModeVM : Observable
    {
        public ModeDef Def { get; set; }
        public string Label => Def.Label;
        public string Glyph => Def.Glyph;
        public string Description => Def.Description;
        public bool Experimental => Def.Experimental;
        public bool Highlight => Def.Kind != ModeKind.Play;
        private bool _enabled; public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
        private string _reason; public string Reason { get => _reason; set { Set(ref _reason, value); Raise(nameof(HasReason)); } }
        public bool HasReason => !string.IsNullOrEmpty(_reason);
        public ICommand Run { get; set; }
    }

    public sealed class BannerVM
    {
        public string Key { get; set; }
        public string Glyph { get; set; } = "";
        public string Text { get; set; }
        public Brush Color { get; set; }
        public Brush Soft { get; set; }
        public string ActionLabel { get; set; }
        public ICommand Action { get; set; }
        public ICommand Dismiss { get; set; }
        /// <summary>Set for a banner about a known issue: "Don't show again" hides both for good (the issue list can bring them back).</summary>
        public string ForeverKey { get; set; }
        public ICommand Forever { get; set; }
        public bool HasForever => Forever != null;
        public bool HasAction => Action != null;
    }

    /// <summary>One kind of controller and what the game does with it (a chip on the game page, with the details as tooltip).</summary>
    public sealed class PadChipVM
    {
        public PadGroup Group { get; private set; }
        public string Glyph { get; private set; }
        public string Title { get; private set; }
        public string Status { get; private set; }
        public string Tip { get; private set; }
        public string Level { get; private set; }   // good | preflight | steam | partial | none | unknown (picks the colour)

        public static bool Works(Compat c) => c == Compat.Native || c == Compat.Preflight || c == Compat.Partial || c == Compat.SteamInput;

        private static readonly (PadGroup group, string glyph, string title, string covers)[] Kinds =
        {
            (PadGroup.Wheel, "", "Wheel", "Steering wheel, pedals, clutch, shifter and handbrake"),
            (PadGroup.Flight, "", "Flight", "Joystick, throttle and rudder pedals"),
            (PadGroup.Panel, "", "Panels", "Button boxes and side panels"),
            (PadGroup.Gamepad, "", "Gamepad", "Xbox-style gamepads"),
            (PadGroup.PlayStation, "", "PlayStation", "DualSense and DualShock"),
        };

        public static List<PadChipVM> For(GameDef g) => Kinds.Select(k =>
        {
            var s = PadTable.For(g, k.group);
            string status, level;
            switch (s.How)
            {
                case Compat.Native: status = "game"; level = "good"; break;
                case Compat.Preflight: status = "Preflight"; level = "preflight"; break;
                case Compat.SteamInput: status = "Steam Input"; level = "steam"; break;
                case Compat.Partial: status = "partly"; level = "partial"; break;
                case Compat.None: status = "not used"; level = "none"; break;
                default: status = "checking"; level = "unknown"; break;
            }
            return new PadChipVM { Group = k.group, Glyph = k.glyph, Title = k.title, Status = status, Level = level, Tip = $"{k.covers}: {s.Label}.\n{s.Note}" };
        }).ToList();
    }

    public sealed class GameVM : Observable
    {
        public GameDef Def { get; }
        public GameVM(GameDef d, int order) { Def = d; Order = order; }
        public int Order { get; }
        public string Shelf => GameCatalog.Shelf(Def);
        public int ShelfRank => GameCatalog.ShelfRank(Def);
        public string Name => Def.Name;
        public string Tagline => Def.Tagline;
        public string Notes => Def.Notes;
        public bool HasNotes => !string.IsNullOrEmpty(Def.Notes);

        // capability badges on the library card
        public bool CanTriple => Def.Modes.Any(m => m.NeedsWideRow) || Def.Modes.Any(m => m.Kind == ModeKind.Bridge);
        public bool Tracks => Def.HeadTracking;
        public bool Hotas => Def.Modes.Any(m => m.Kind == ModeKind.Bridge);

        // controllers: one chip per kind (game page), and a plane / car icon on the card when the game uses them
        public List<PadChipVM> PadChips => PadChipVM.For(Def);
        public bool FlightPads => PadChipVM.Works(PadTable.For(Def, PadGroup.Flight).How);
        public bool WheelPads => PadChipVM.Works(PadTable.For(Def, PadGroup.Wheel).How);
        public string FlightTip => PadChips.First(c => c.Group == PadGroup.Flight).Tip;
        public string WheelTip => PadChips.First(c => c.Group == PadGroup.Wheel).Tip;

        private string _dir; public string InstallDir { get => _dir; set { Set(ref _dir, value); Raise(nameof(Installed)); Raise(nameof(NotInstalled)); Raise(nameof(InstallText)); Raise(nameof(StatusText)); } }
        public bool Installed => _dir != null;
        public bool NotInstalled => _dir == null;
        private string _platform; public string Platform { get => _platform; set { Set(ref _platform, value); Raise(nameof(InstallText)); } }
        public string InstallText => _dir == null ? "Not installed on this PC" : _platform != null ? $"{_platform}  ·  {_dir}" : _dir;

        private bool _running; public bool Running { get => _running; set { Set(ref _running, value); Raise(nameof(StatusText)); } }
        public string StatusText => _running ? "RUNNING" : _dir != null ? "INSTALLED" : "NOT INSTALLED";

        private ImageSource _capsule; public ImageSource Capsule { get => _capsule; set { Set(ref _capsule, value); Raise(nameof(HasCapsule)); } }
        private string _capsuleViewbox = "0,0,1,1"; public string CapsuleViewbox { get => _capsuleViewbox; set => Set(ref _capsuleViewbox, value); }
        public bool HasCapsule => _capsule != null;
        private ImageSource _hero; public ImageSource Hero { get => _hero; set { Set(ref _hero, value); Raise(nameof(HasHero)); } }
        public bool HasHero => _hero != null;
        private ImageSource _logo; public ImageSource Logo { get => _logo; set { Set(ref _logo, value); Raise(nameof(HasLogo)); Raise(nameof(NoLogo)); } }
        public bool HasLogo => _logo != null;
        public bool NoLogo => _logo == null;
        public bool? ArtGray { get; set; }   // which variant is loaded (grey = not installed)

        // head tracking switch
        public bool ShowOpenTrack => Def.HeadTracking;
        public string TrackingLabel =>
            Def.Tracking == HeadTrack.CameraMod ? "Head tracking through camera mod (OpenTrack starts with the game; next launch)"
            :
            Def.Tracking == HeadTrack.Udp ? "Head tracking through the SB2 bridge (OpenTrack starts with the game)"
            : Def.Tracking == HeadTrack.Mouse ? "Head tracking as mouse-look (OpenTrack, experimental)"
            : "Head tracking (OpenTrack starts with the game)";
        public Action<GameVM, bool> OpenTrackToggled;
        public bool OpenTrackAuto
        {
            get => Settings.Current.StartsOpenTrack(Def);
            set { Settings.Current.SetOpenTrack(Def.Id, value); Raise(nameof(OpenTrackAuto)); OpenTrackToggled?.Invoke(this, value); }
        }
        public void RefreshOpenTrack() => Raise(nameof(OpenTrackAuto));

        // optional joystick → keys (games that don't read joysticks)
        public bool ShowStickKeys => StickKeys.HasProfile(Def);
        public Action<GameVM, bool> StickKeysToggled;
        public bool StickKeysOn
        {
            get => Settings.Current.StickKeysOn(Def);
            set { Settings.Current.SetStickKeys(Def.Id, value); Raise(nameof(StickKeysOn)); StickKeysToggled?.Invoke(this, value); }
        }

        // optional wheel centring force (games that let you drive with a wheel but send it no force)
        public bool ShowWheelForce => WheelForce.Offered(Def);
        public Action<GameVM, bool> WheelForceToggled;
        public bool WheelForceOn
        {
            get => Settings.Current.WheelForceOn(Def);
            set { Settings.Current.SetWheelForce(Def.Id, value); Raise(nameof(WheelForceOn)); WheelForceToggled?.Invoke(this, value); }
        }

        public ObservableCollection<ModeVM> Modes { get; } = new ObservableCollection<ModeVM>();
        public ObservableCollection<CheckVM> Checks { get; } = new ObservableCollection<CheckVM>();
        public ObservableCollection<CheckVM> Issues { get; } = new ObservableCollection<CheckVM>();
        private string _issuesNote; public string IssuesNote { get => _issuesNote; set { Set(ref _issuesNote, value); Raise(nameof(HasIssues)); } }
        public bool HasIssues => !string.IsNullOrEmpty(_issuesNote);
        public ObservableCollection<ActionVM> Actions { get; } = new ObservableCollection<ActionVM>();
        public ObservableCollection<ActionVM> GetActions { get; } = new ObservableCollection<ActionVM>();

        // ---------- artwork ----------
        public static ImageSource Load(string path, int decodeWidth, bool gray)
        {
            if (path == null || !File.Exists(path)) return null;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                b.UriSource = new Uri(path);
                if (decodeWidth > 0) b.DecodePixelWidth = decodeWidth;
                b.EndInit(); b.Freeze();
                if (!gray) return b;
                var g = new FormatConvertedBitmap(b, PixelFormats.Gray8, null, 0); g.Freeze();
                return g;
            }
            catch { return null; }
        }
    }
}
