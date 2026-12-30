using System;
using Noesis;

namespace VlsCellMenu
{
    /// <summary>The line every weapon asks with: "Fire at Track 7004?", Permit and Deny.</summary>
    internal sealed class Permission
    {
        public const string Waiting = "Waiting for your permission";
        public readonly Grid Root = new Grid { Height = 30 };
        private readonly TextBlock _ask = Ui.Text("", 13, Ui.Amber);
        private readonly Button2 _permit, _deny;

        public Permission(string permitTip, string denyTip, Action permit, Action deny)
        {
            _permit = new Button2("PERMIT", permit, Ui.Red);
            Ui.Tip(_permit.Box, permitTip);
            _deny = new Button2("DENY", deny);
            Ui.Tip(_deny.Box, denyTip);
            _ask.TextTrimming = TextTrimming.CharacterEllipsis;
            FrameworkElement[] parts = { _ask, _permit.Box, _deny.Box };
            for (int i = 0; i < 3; i++)
            {
                Root.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(parts[i], i);
                Root.Children.Add(parts[i]);
            }
            Show(null);
        }

        /// <param name="question">null: nothing to ask</param>
        /// <param name="given">permission was given: the only button left takes it back</param>
        public void Show(string question, bool given = false)
        {
            Root.Visibility = question != null ? Visibility.Visible : Visibility.Collapsed;
            if (question == null) return;
            if (_ask.Text != question) { _ask.Text = question; Ui.Tip(_ask, question); }
            _ask.Foreground = given ? Ui.Red : Ui.Amber;
            _permit.Show(!given);
            _deny.Set(given ? "HOLD FIRE" : "DENY", true, false);
        }
    }
}
