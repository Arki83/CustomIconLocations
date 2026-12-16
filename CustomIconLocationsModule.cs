using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Modules;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;

namespace CustomIconLocations {

    [Export(typeof(Module))]
    public class CustomIconLocationsModule : Module {

        private static readonly Logger Logger = Logger.GetLogger<CustomIconLocationsModule>();

        // Blish's own default placement of the bar (see CornerIcon: ICON_SIZE * ICON_POSITION = 30 * 10).
        private const int BlishDefaultBarX = 300;

        private SettingEntry<int>    _x;      // pixels from the left edge of the game window
        private SettingEntry<int>    _y;      // pixels from the top edge of the game window
        private SettingEntry<string> _order;  // icon labels joined by '|', left to right

        private List<CornerIcon>                 _icons  = new List<CornerIcon>();
        private Dictionary<CornerIcon, string>   _labels = new Dictionary<CornerIcon, string>();
        private CornerIcon                       _pinned;   // Blish's own menu icon, always slot 1

        private bool  _dirty = true;
        private Point _lastResolution;
        private float _lastScale;

        /// <summary>Raised when the icon set, icon order, resolution or UI scale changed.</summary>
        public event EventHandler LayoutChanged;

        [ImportingConstructor]
        public CustomIconLocationsModule([Import("ModuleParameters")] ModuleParameters moduleParameters)
            : base(moduleParameters) { }

        // ---------------------------------------------------------------- settings

        protected override void DefineSettings(SettingCollection settings) {
            _x     = settings.DefineSetting("x",     0,  () => "X position (px)", () => "Distance from the left edge of the game window.");
            _y     = settings.DefineSetting("y",     0,  () => "Y position (px)", () => "Distance from the top edge of the game window.");
            _order = settings.DefineSetting("order", "", () => "Icon order",      () => "Managed by the settings view.");
        }

        public override IView GetSettingsView() => new LocationSettingsView(this);

        // ---------------------------------------------------------------- lifecycle

        protected override void Initialize() { }

        protected override Task LoadAsync() {
            var screen = GameService.Graphics.SpriteScreen;
            screen.ChildAdded   += OnChildChanged;
            screen.ChildRemoved += OnChildChanged;
            _dirty = true;
            return Task.CompletedTask;
        }

        protected override void Update(GameTime gameTime) {
            if (_dirty) {
                _dirty = false;
                RefreshIcons();
            }

            // Resolution / UI scale changes move the slider limits.
            if (Resolution != _lastResolution || Math.Abs(Scale - _lastScale) > 0.0001f) {
                _lastResolution = Resolution;
                _lastScale      = Scale;
                LayoutChanged?.Invoke(this, EventArgs.Empty);
            }

            ApplyLayout();
        }

        protected override void Unload() {
            var screen = GameService.Graphics.SpriteScreen;
            screen.ChildAdded   -= OnChildChanged;
            screen.ChildRemoved -= OnChildChanged;

            // Blish only re-runs its own icon layout when something changes, so nudge it
            // to put every icon back where it belongs.
            CornerIcon.LeftOffset += 1;
            CornerIcon.LeftOffset -= 1;
        }

        private void OnChildChanged(object sender, ChildChangedEventArgs e) {
            if (e.ChangedChild is CornerIcon) _dirty = true;
        }

        // ---------------------------------------------------------------- icon discovery

        // Note: this is deliberately NOT filtered on Visible. Blish toggles Visible when the
        // menu bar fades out in combat / loading screens, and its own layout counts every icon.
        private void RefreshIcons() {
            var all = GameService.Graphics.SpriteScreen.Children
                                 .OfType<CornerIcon>()
                                 .OrderByDescending(i => i.Priority)   // Blish's default order
                                 .ToList();

            // Unique, human-readable label per icon (duplicate names get " #2", " #3", ...).
            var seen   = new Dictionary<string, int>();
            var labels = new Dictionary<CornerIcon, string>();
            foreach (var icon in all) {
                string name = string.IsNullOrWhiteSpace(icon.IconName) ? "Unnamed icon" : icon.IconName;
                seen.TryGetValue(name, out int n);
                seen[name] = ++n;
                labels[icon] = n == 1 ? name : $"{name} #{n}";
            }

            // Blish's own menu icon is always pinned to slot 1; everything else follows the saved order
            // (icons we've never seen go to the end, stable sort).
            var main  = GameService.Overlay.BlishMenuIcon;
            _pinned   = main != null && all.Contains(main) ? main : null;

            var saved = _order.Value.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var movable = all.Where(i => i != _pinned).OrderBy(i => {
                int idx = saved.IndexOf(labels[i]);
                return idx < 0 ? int.MaxValue : idx;
            }).ToList();

            _icons = new List<CornerIcon>();
            if (_pinned != null) _icons.Add(_pinned);
            _icons.AddRange(movable);
            _labels = labels;

            LayoutChanged?.Invoke(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- measurements

        /// <summary>Game window size in pixels.</summary>
        public Point Resolution => GameService.Graphics.Resolution;

        /// <summary>Blish's UI scale. Icon positions are in UI units; the sliders are in pixels.</summary>
        public float Scale => GameService.Graphics.UIScaleMultiplier;

        public int ActiveIconCount => _icons.Count;

        /// <summary>True when Blish's own icon is pinned to slot 1 (it is not user-orderable).</summary>
        public bool HasPinnedFirst => _pinned != null;

        /// <summary>Labels of the icons the user can order (everything except the pinned Blish icon).</summary>
        public IReadOnlyList<string> OrderedLabels => _icons.Where(i => i != _pinned).Select(i => _labels[i]).ToList();

        public int BarWidthPx  => (int)Math.Ceiling(_icons.Sum(i => i.Width) * Scale);
        public int BarHeightPx => _icons.Count == 0 ? 0 : (int)Math.Ceiling(_icons.Max(i => i.Height) * Scale);

        public int MaxX => Math.Max(0, Resolution.X - BarWidthPx);
        public int MaxY => Math.Max(0, Resolution.Y - BarHeightPx);

        /// <summary>The stored value, limited to what currently fits on screen.</summary>
        public int X => MathHelper.Clamp(_x.Value, 0, MaxX);
        public int Y => MathHelper.Clamp(_y.Value, 0, MaxY);

        // ---------------------------------------------------------------- changes from the settings view

        public void SetX(int px) => _x.Value = MathHelper.Clamp(px, 0, MaxX);
        public void SetY(int px) => _y.Value = MathHelper.Clamp(px, 0, MaxY);

        /// <summary>Put the icon with the given label into a slot (0-based among the orderable icons); the icon that was there swaps places with it.</summary>
        public void SetSlot(int slot, string label) {
            var labels = OrderedLabels.ToList();
            int from = labels.IndexOf(label);
            if (from < 0 || slot < 0 || slot >= labels.Count || from == slot) return;

            string tmp = labels[slot];
            labels[slot] = labels[from];
            labels[from] = tmp;
            _order.Value = string.Join("|", labels);
            RefreshIcons();
        }

        public void ResetToBlishDefaults() {
            _order.Value = "";
            _x.Value     = (int)Math.Round((BlishDefaultBarX + CornerIcon.LeftOffset) * Scale);
            _y.Value     = 0;
            RefreshIcons();
        }

        // ---------------------------------------------------------------- positioning

        // Runs every frame because Blish re-lays-out the bar whenever any icon is added/removed
        // or changes priority; doing it each frame keeps us on top without hooking its internals.
        private void ApplyLayout() {
            float scale = Scale <= 0f ? 1f : Scale;
            int   cursor = (int)Math.Round(X / scale);
            int   top    = (int)Math.Round(Y / scale);

            foreach (var icon in _icons) {
                icon.Location = new Point(cursor, top);   // no-op if unchanged
                cursor += icon.Width;
            }
        }
    }
}
