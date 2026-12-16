using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;

namespace CustomIconLocations {

    public class LocationSettingsView : View {

        private readonly CustomIconLocationsModule _module;

        private FlowPanel      _root;
        private FlowPanel      _slotsPanel;
        private Label          _info;
        private AxisRow        _xRow, _yRow;
        private List<Dropdown> _dropdowns = new List<Dropdown>();
        private bool           _syncing;

        public LocationSettingsView(CustomIconLocationsModule module) {
            _module = module;
        }

        private class AxisRow {
            public TrackBar Bar;
            public TextBox  Box;
            public Func<int> Get, Max;
            public Action<int> Set;
        }

        // ---------------------------------------------------------------- build

        protected override void Build(Container buildPanel) {
            _root = new FlowPanel {
                Size                = buildPanel.ContentRegion.Size,
                FlowDirection       = ControlFlowDirection.SingleTopToBottom,
                ControlPadding      = new Vector2(0, 8),
                OuterControlPadding = new Vector2(10, 10),
                Parent              = buildPanel
            };
            _root.CanScroll = true;

            _info = new Label {
                AutoSizeWidth  = true,
                AutoSizeHeight = true,
                Parent         = _root
            };

            _xRow = MakeAxisRow("X", () => _module.X, () => _module.MaxX, _module.SetX);
            _yRow = MakeAxisRow("Y", () => _module.Y, () => _module.MaxY, _module.SetY);

            new Label {
                Text           = "Icon order (left to right)",
                AutoSizeWidth  = true,
                AutoSizeHeight = true,
                Parent         = _root
            };

            _slotsPanel = new FlowPanel {
                Size             = new Point(560, 10),
                FlowDirection    = ControlFlowDirection.SingleTopToBottom,
                ControlPadding   = new Vector2(0, 4),
                HeightSizingMode = SizingMode.AutoSize,
                Parent           = _root
            };

            var reset = new StandardButton {
                Text   = "Reset to Blish default",
                Width  = 200,
                Parent = _root
            };
            reset.Click += (s, e) => _module.ResetToBlishDefaults();

            _module.LayoutChanged += OnLayoutChanged;
            RebuildSlots();
            SyncAll();
        }

        protected override void Unload() {
            _module.LayoutChanged -= OnLayoutChanged;
            _dropdowns.Clear();
            _root?.Dispose();
        }

        private AxisRow MakeAxisRow(string title, Func<int> get, Func<int> max, Action<int> set) {
            var row = new FlowPanel {
                Size             = new Point(560, 32),
                FlowDirection    = ControlFlowDirection.SingleLeftToRight,
                ControlPadding   = new Vector2(10, 0),
                Parent           = _root
            };

            new Label {
                Text              = title,
                Size              = new Point(20, 27),
                VerticalAlignment = VerticalAlignment.Middle,
                Parent            = row
            };

            var data = new AxisRow { Get = get, Max = max, Set = set };

            data.Bar = new TrackBar {
                MinValue = 0,
                MaxValue = 1,
                Size     = new Point(340, 16),
                Parent   = row
            };

            data.Box = new TextBox {
                Size   = new Point(80, 27),
                Parent = row
            };

            new Label {
                Text              = "px",
                Size              = new Point(24, 27),
                VerticalAlignment = VerticalAlignment.Middle,
                Parent            = row
            };

            data.Bar.ValueChanged += (s, e) => {
                if (_syncing) return;
                set((int)e.Value);
                SyncAll();
            };

            EventHandler<EventArgs> commit = (s, e) => CommitText(data);
            data.Box.EnterPressed += commit;
            data.Box.InputFocusChanged += (s, e) => { if (!e.Value) CommitText(data); };

            return data;
        }

        // ---------------------------------------------------------------- syncing

        private void CommitText(AxisRow row) {
            if (_syncing) return;
            if (int.TryParse(row.Box.Text.Trim(), out int value)) {
                row.Set(value);
            }
            SyncAll();   // also snaps invalid / out-of-range text back to a valid number
        }

        private void SyncAxis(AxisRow row) {
            row.Bar.MaxValue = Math.Max(1, row.Max());
            row.Bar.Value    = row.Get();
            row.Box.Text     = row.Get().ToString();
        }

        private void SyncAll() {
            _syncing = true;
            try {
                SyncAxis(_xRow);
                SyncAxis(_yRow);

                var res = _module.Resolution;
                _info.Text =
                    $"Game resolution: {res.X} x {res.Y}   |   UI scale: {_module.Scale:0.##}\n" +
                    $"Active icons: {_module.ActiveIconCount}   |   Bar size: {_module.BarWidthPx} x {_module.BarHeightPx} px\n" +
                    $"Allowed range:  X 0 - {_module.MaxX}   |   Y 0 - {_module.MaxY}   (0,0 = top-left)";
            } finally {
                _syncing = false;
            }
        }

        private void OnLayoutChanged(object sender, EventArgs e) {
            var labels = _module.OrderedLabels;

            bool sameSet = labels.Count == _dropdowns.Count
                        && _dropdowns.All(d => d.Items.SequenceEqual(labels.OrderBy(l => l)));

            if (sameSet) {
                // Only the order (or the limits) changed: update selections in place.
                _syncing = true;
                try {
                    for (int i = 0; i < _dropdowns.Count; i++) _dropdowns[i].SelectedItem = labels[i];
                } finally {
                    _syncing = false;
                }
            } else {
                RebuildSlots();
            }

            SyncAll();
        }

        // ---------------------------------------------------------------- icon slots

        private void RebuildSlots() {
            _syncing = true;
            try {
                _slotsPanel.ClearChildren();
                _dropdowns.Clear();

                var ordered = _module.OrderedLabels;
                var sorted  = ordered.OrderBy(l => l).ToList();   // dropdown lists are alphabetical
                int first   = _module.HasPinnedFirst ? 2 : 1;     // slot number shown for the first dropdown

                if (_module.HasPinnedFirst) {
                    var pinnedRow = new FlowPanel {
                        Size           = new Point(560, 30),
                        FlowDirection  = ControlFlowDirection.SingleLeftToRight,
                        ControlPadding = new Vector2(10, 0),
                        Parent         = _slotsPanel
                    };

                    new Label {
                        Text              = "Slot 1",
                        Size              = new Point(60, 27),
                        VerticalAlignment = VerticalAlignment.Middle,
                        Parent            = pinnedRow
                    };

                    new Label {
                        Text              = "Blish HUD",
                        Size              = new Point(300, 27),
                        VerticalAlignment = VerticalAlignment.Middle,
                        Parent            = pinnedRow
                    };
                }

                for (int i = 0; i < ordered.Count; i++) {
                    int slot = i;

                    var row = new FlowPanel {
                        Size           = new Point(560, 30),
                        FlowDirection  = ControlFlowDirection.SingleLeftToRight,
                        ControlPadding = new Vector2(10, 0),
                        Parent         = _slotsPanel
                    };

                    new Label {
                        Text              = $"Slot {slot + first}",
                        Size              = new Point(60, 27),
                        VerticalAlignment = VerticalAlignment.Middle,
                        Parent            = row
                    };

                    var dd = new Dropdown { Width = 300, Parent = row };
                    foreach (var label in sorted) dd.Items.Add(label);
                    dd.SelectedItem = ordered[slot];

                    dd.ValueChanged += (s, e) => {
                        if (_syncing) return;
                        _module.SetSlot(slot, e.CurrentValue);
                    };

                    _dropdowns.Add(dd);
                }
            } finally {
                _syncing = false;
            }
        }
    }
}
