using System;
using System.Collections.Generic;
using Noesis;
using SeaPower;

namespace VlsCellMenu
{
    /// <summary>What the VLS or the arm launchers wait for on Semi-Automatic: a line for each target, nearest first.</summary>
    internal sealed class VlsAsks
    {
        private const int Lines = 4;
        public readonly Border Root;
        private readonly Ship _ship;
        private readonly TextBlock _title = Ui.Text(Permission.Waiting, 12, Ui.Amber);
        private readonly List<(Permission row, ObjectBase[] target)> _rows = new List<(Permission, ObjectBase[])>();
        private readonly Permission _all;

        public VlsAsks(Ship ship, Action refresh)
        {
            string who = ship.IsDeck ? "The arm launchers" : "The VLS", leave = ship.IsDeck ? " leave " : " leaves ", until = " alone until you turn the switch";
            _ship = ship;
            var s = new StackPanel();
            s.Children.Add(_title);
            for (int i = 0; i < Lines; i++)
            {
                var target = new ObjectBase[1];
                var row = new Permission(who + " may fire at this target, without asking again", who + leave + "this target" + until,
                    () => { ship.Permit(target[0], true); refresh(); }, () => { ship.Permit(target[0], false); refresh(); });
                _rows.Add((row, target));
                s.Children.Add(row.Root);
            }
            void All(bool yes) { foreach (ObjectBase t in ship.Asking()) ship.Permit(t, yes); refresh(); }
            _all = new Permission(who + " may fire at all of them, without asking again", who + leave + "all of them" + until, () => All(true), () => All(false));
            s.Children.Add(_all.Root);
            Root = new Border { Background = Ui.Card, BorderBrush = Ui.Amber, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10, 4, 6, 4), Child = s };
        }

        public void Draw()
        {
            List<ObjectBase> asking = _ship.Asking();
            int count = asking.Count;
            Root.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // a line keeps its target while it asks, so that a click does not hit another
            foreach (var r in _rows) if (r.target[0] == null || !asking.Remove(r.target[0])) r.target[0] = null;
            foreach (var r in _rows)
            {
                if (r.target[0] == null && asking.Count > 0) { r.target[0] = asking[0]; asking.RemoveAt(0); }
                r.row.Show(r.target[0] == null ? null : Describe.FireAt(_ship.Unit, r.target[0]));
            }
            _all.Show(count < 2 ? null : "Fire at all " + count + "?");
        }
    }
}
