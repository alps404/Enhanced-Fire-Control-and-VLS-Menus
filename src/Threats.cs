using System;
using System.Collections.Generic;
using System.Linq;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>The list of air tracks coming in, soonest first. Rows stay in place and are reused, so that a click does not miss.</summary>
    internal sealed class ThreatList
    {
        private sealed class Row { public ObjectBase Unit; public Border Line; public TextBlock Title, Range, Time, Tag, Missed; }

        public readonly FrameworkElement Root;
        private readonly StackPanel _list = new StackPanel();
        private readonly TextBlock _note = Ui.Text("", 12, Ui.Dim);
        private readonly List<Row> _rows = new List<Row>();
        private readonly Action<ObjectBase> _click;
        private readonly string _hint, _order;
        private readonly bool _misses;

        public ThreatList(string title, string hint, Action<ObjectBase> click, string order = "soonest first", bool misses = true)
        {
            _misses = misses;
            _click = click;
            _hint = hint;
            _order = order;
            var s = new StackPanel();
            s.Children.Add(_note);
            s.Children.Add(_list);
            Root = Ui.Display(title, Frame.Scroll(s));
        }

        /// <param name="tag">the word at the lower right, green</param>
        public void Draw(List<Threat> now, Func<ObjectBase, bool> selected, Func<ObjectBase, string> tag)
        {
            _note.Text = now.Count == 0 ? "None detected" : now.Count + (now.Count == 1 ? " track" : " tracks") + ", " + _order + (_hint == "" ? "" : ". " + _hint);
            while (_rows.Count > now.Count) { _list.Children.Remove(_rows[_rows.Count - 1].Line); _rows.RemoveAt(_rows.Count - 1); }
            while (_rows.Count < now.Count) { Row r = Make(); _rows.Add(r); _list.Children.Add(r.Line); }
            for (int i = 0; i < now.Count; i++)
            {
                Threat t = now[i];
                Row r = _rows[i];
                r.Unit = t.Unit;
                bool on = selected(t.Unit);
                r.Title.Text = t.Track.Id + (t.Track.Identified.Value ? "  " + t.Unit.DisplayNameShort : "  " + Kind(t.Unit)) + (t.Friendly ? "  FRIENDLY" : t.Hostile ? "" : "  (unidentified)");
                r.Range.Text = t.Bearing.ToString("000") + "°   " + Ui.Nm(t.Range) + (t.Towards != null ? "   to " + t.Towards.DisplayNameShort : "");
                r.Time.Text = t.Seconds < 0 ? "" : t.Seconds >= 600 ? ">10 min" : (int)t.Seconds / 60 + ":" + ((int)t.Seconds % 60).ToString("00");
                r.Time.Foreground = t.Seconds < 60 ? Ui.Red : t.Seconds < 150 ? Ui.Amber : Ui.Dim;
                r.Tag.Text = tag(t.Unit);
                int missed = _misses ? Fates.MissedAt(t.Unit) : 0;
                r.Missed.Text = missed == 0 ? "" : missed + " missed";
                r.Missed.Visibility = missed == 0 ? Visibility.Collapsed : Visibility.Visible;
                r.Line.Background = on ? Ui.Selected : Ui.Card;
                r.Title.Foreground = t.Friendly ? Ui.Amber : Ui.White;
                r.Line.BorderBrush = on ? Ui.Bright : t.Friendly ? Ui.Amber : t.Hostile ? Ui.Red : Ui.Line;
            }
        }

        private static string Kind(ObjectBase o) { return o is Missile ? "Missile" : o is Aircraft ? "Aircraft" : o is Helicopter ? "Helicopter" : o is Torpedo ? "Torpedo" : o is Submarine ? "Submarine" : o is Vessel ? "Ship" : o is LandUnit ? "Land target" : "Bomb"; }

        private Row Make()
        {
            var r = new Row { Title = Ui.Text("", 13), Range = Ui.Text("", 12, Ui.Dim), Time = Ui.Text("", 14), Tag = Ui.Text("", 12, Ui.Green), Missed = Ui.Text("", 12, Ui.Amber) };
            Ui.Tip(r.Missed, "Fired at this track and ended without a hit: shot down, decoyed or gone astray");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Add(FrameworkElement t, int row, int col) { Grid.SetRow(t, row); Grid.SetColumn(t, col); if (col == 1) t.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(t); }
            Add(r.Title, 0, 0);
            Add(r.Time, 0, 1);
            Add(r.Range, 1, 0);
            var counts = new StackPanel { Orientation = Orientation.Horizontal };
            counts.Children.Add(r.Tag);
            counts.Children.Add(r.Missed);
            Add(counts, 1, 1);
            r.Line = new Border { BorderThickness = new Thickness(3, 1, 1, 1), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(7, 3, 0, 3), Child = g };
            Ui.OnClick(r.Line, () => { if (r.Unit != null) _click(r.Unit); });
            return r;
        }
    }
}
