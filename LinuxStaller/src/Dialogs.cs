using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace MSXCore.Staller
{
    internal static class Dialogs
    {
        private static Window BuildWindow(string title, string message, out ScrollViewer scroll)
        {
            TextBlock text = new TextBlock();
            text.Text = message;
            text.TextWrapping = TextWrapping.Wrap;
            text.FontSize = 13;

            scroll = new ScrollViewer();
            scroll.Content = text;
            scroll.MaxHeight = 420;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

            Window dlg = new Window();
            dlg.Title = title;
            dlg.Width = 580;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.CanResize = false;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dlg.ShowInTaskbar = false;
            return dlg;
        }

        private static void Layout(Window dlg, ScrollViewer scroll, params Button[] buttons)
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Spacing = 8;
            row.HorizontalAlignment = HorizontalAlignment.Right;
            row.Margin = new Thickness(0, 12, 0, 0);
            for (int i = 0; i < buttons.Length; i++) row.Children.Add(buttons[i]);
            DockPanel.SetDock(row, Dock.Bottom);

            DockPanel dock = new DockPanel();
            dock.Margin = new Thickness(16);
            dock.Children.Add(row);
            dock.Children.Add(scroll);
            dlg.Content = dock;
        }

        public static async Task<bool> Confirm(Window owner, string title, string message,
            string yesText, string noText, bool danger)
        {
            ScrollViewer scroll;
            Window dlg = BuildWindow(title, message, out scroll);

            Button yes = new Button();
            yes.Content = yesText;
            yes.MinWidth = 92;
            if (!danger) yes.Classes.Add("accent");
            else
            {
                yes.Background = new SolidColorBrush(Color.FromRgb(178, 34, 34));
                yes.Foreground = Brushes.White;
            }
            Button no = new Button();
            no.Content = noText;
            no.MinWidth = 92;
            yes.Click += delegate { dlg.Close(true); };
            no.Click += delegate { dlg.Close(false); };
            Layout(dlg, scroll, no, yes);
            dlg.Opened += delegate { try { no.Focus(); } catch { } };
            return await dlg.ShowDialog<bool>(owner);
        }

        public static async Task Info(Window owner, string title, string message, bool warning)
        {
            ScrollViewer scroll;
            Window dlg = BuildWindow(title, message, out scroll);

            Button ok = new Button();
            ok.Content = "OK";
            ok.MinWidth = 92;
            ok.Classes.Add("accent");
            ok.Click += delegate { dlg.Close(true); };
            Layout(dlg, scroll, ok);
            dlg.Opened += delegate { try { ok.Focus(); } catch { } };
            await dlg.ShowDialog<bool>(owner);
        }
    }
}
