using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace MSXCore.Staller
{
    internal sealed class MainWindow : Window
    {
        private ImageSource image;
        private ImageLayout layout;
        private string imageError = "";
        private string imageOverridePath = "";
        private List<DiskInfo> disks = new List<DiskInfo>();
        private bool allowInternal;
        private bool updatingUi;
        private bool running;
        private string msxMount = "";
        private string msxPartition = "";
        private string lastProgressMessage = "";
        private string cancelFile = "";
        private Process currentProcess;
        private string resultKind;
        private string resultError = "";
        private string resultPart = "";
        private string resultMount = "";
        private readonly List<string> stderrLines = new List<string>();
        private readonly DispatcherTimer pollTimer;

        private ListBox lvDisks;
        private CheckBox chkInternal;
        private CheckBox chkCustomMsx;
        private CheckBox chkPersist;
        private NumericUpDown numMsx;
        private TextBlock lblBaseInfo;
        private TextBlock lblPersistInfo;
        private SelectableTextBlock lblSummary;
        private TextBlock lblStatus;
        private ProgressBar progress;
        private TextBox txtLog;
        private Button btnStart;
        private Button btnCancel;
        private Button btnRefresh;
        private Button btnOpen;

        private static readonly IBrush DangerBrush = new SolidColorBrush(Color.FromRgb(178, 34, 34));
        private static readonly IBrush DimBrush = Brushes.Gray;
        private static readonly IBrush GroupBorderBrush = new SolidColorBrush(Color.FromRgb(160, 160, 160));
        private static readonly FontFamily MonoFont = new FontFamily("monospace");

        public MainWindow()
        {
            Title = "MSXCore LinuxStaller (" + EmbeddedImageSource.Architecture + ")";
            Width = 1020;
            Height = 840;
            MinWidth = 900;
            MinHeight = 720;
            CanResize = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            InitializeUi();
            LoadImage();
            try
            {
                disks = DiskEnumerator.ListDisks();
            }
            catch (Exception ex)
            {
                AppendLog("ERROR listing disks: " + ex.Message);
                lblStatus.Text = "Cannot enumerate disks: " + ex.Message;
            }
            FillDiskList("");
            if (image == null)
                AppendLog("ERROR: " + imageError);
            else
                AppendLog("ISO/EFI slice ready: " + Util.FormatBytes(layout.ImageBytes) +
                    (image.Sha256Hex.Length > 0 ? " (SHA-256 " + image.Sha256Hex + ")" : " (external image)"));
            AppendLog("Detected " + disks.Count.ToString(CultureInfo.InvariantCulture) + " disk(s).");
            pollTimer = new DispatcherTimer();
            pollTimer.Interval = TimeSpan.FromSeconds(3);
            pollTimer.Tick += delegate { PollDisks(); };
            pollTimer.Start();
            UpdatePlan();
            Closing += OnWindowClosing;

            if (App.SmokeTest)
            {
                DispatcherTimer t = new DispatcherTimer();
                t.Interval = TimeSpan.FromMilliseconds(1500);
                t.Tick += delegate
                {
                    t.Stop();
                    Console.WriteLine("GUI_SMOKE_OK");
                    Console.Out.Flush();
                    Close();
                };
                t.Start();
            }
        }

        // ---------- UI construction ----------

        private static Control Group(string title, Control child)
        {
            StackPanel sp = new StackPanel();
            sp.Spacing = 4;
            TextBlock header = new TextBlock();
            header.Text = title;
            header.FontWeight = FontWeight.SemiBold;
            header.FontSize = 13;
            sp.Children.Add(header);
            Border border = new Border();
            border.BorderBrush = GroupBorderBrush;
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = new CornerRadius(4);
            border.Padding = new Thickness(10, 8, 10, 8);
            border.Child = child;
            sp.Children.Add(border);
            return sp;
        }

        private static Control MakeRow(string[] cells, IBrush foreground, bool bold)
        {
            Grid g = new Grid();
            g.ColumnDefinitions = new ColumnDefinitions("120,*,90,210,230");
            for (int i = 0; i < cells.Length && i < 5; i++)
            {
                TextBlock tb = new TextBlock();
                tb.Text = cells[i] ?? "";
                tb.FontSize = 12;
                tb.Margin = new Thickness(4, 1, 4, 1);
                tb.VerticalAlignment = VerticalAlignment.Center;
                tb.TextTrimming = TextTrimming.CharacterEllipsis;
                if (bold) tb.FontWeight = FontWeight.SemiBold;
                if (foreground != null) tb.Foreground = foreground;
                Grid.SetColumn(tb, i);
                g.Children.Add(tb);
            }
            return g;
        }

        private void InitializeUi()
        {
            Grid root = new Grid();
            root.Margin = new Thickness(14, 10, 14, 10);
            root.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto");

            // Title
            TextBlock title = new TextBlock();
            title.Text = "MSXCore LinuxStaller (" + EmbeddedImageSource.Architecture + ") - write " + EmbeddedImageSource.ProductName + " to a USB drive or disk";
            title.FontSize = 17;
            title.FontWeight = FontWeight.Bold;
            title.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            // Target group
            lvDisks = new ListBox();
            lvDisks.Height = 150;
            lvDisks.SelectionMode = SelectionMode.Single;
            lvDisks.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            lvDisks.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            lvDisks.SelectionChanged += delegate { OnDiskSelectionChanged(); };

            StackPanel targetContent = new StackPanel();
            targetContent.Spacing = 6;
            targetContent.Children.Add(MakeRow(new string[] { "Disk", "Model / device", "Size", "Type / bus", "Mount points / labels" }, null, true));
            targetContent.Children.Add(lvDisks);

            Grid targetBottom = new Grid();
            targetBottom.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            chkInternal = new CheckBox();
            chkInternal.Content = "Allow internal disks (SATA / NVMe / eMMC / virtual) - ALL DATA WILL BE DESTROYED";
            chkInternal.Foreground = DangerBrush;
            chkInternal.FontSize = 12;
            chkInternal.Click += OnInternalClick;
            Grid.SetColumn(chkInternal, 0);
            targetBottom.Children.Add(chkInternal);

            btnRefresh = new Button();
            btnRefresh.Content = "Refresh devices";
            btnRefresh.MinWidth = 130;
            btnRefresh.Margin = new Thickness(8, 0, 0, 0);
            btnRefresh.Click += delegate { ManualRefresh(); };
            Grid.SetColumn(btnRefresh, 1);
            targetBottom.Children.Add(btnRefresh);
            targetContent.Children.Add(targetBottom);

            Control targetGroup = Group("Target device", targetContent);
            targetGroup.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(targetGroup, 1);
            root.Children.Add(targetGroup);

            // Options group (two columns)
            Grid opts = new Grid();
            opts.ColumnDefinitions = new ColumnDefinitions("*,16,*");
            opts.Margin = new Thickness(0, 0, 0, 8);

            StackPanel msxPanel = new StackPanel();
            msxPanel.Spacing = 6;
            chkCustomMsx = new CheckBox();
            chkCustomMsx.Content = "Custom MSXMEDIA partition size";
            chkCustomMsx.Click += delegate { OnOptionsChanged(); };
            msxPanel.Children.Add(chkCustomMsx);

            Grid msxRow = new Grid();
            msxRow.ColumnDefinitions = new ColumnDefinitions("170,*");
            numMsx = new NumericUpDown();
            numMsx.MinWidth = 170;
            numMsx.Minimum = Planner.MinMsxMiB;
            numMsx.Maximum = Planner.MaxMsxMiB;
            numMsx.Value = 2048;
            numMsx.Increment = 256;
            numMsx.FormatString = "0";
            numMsx.IsEnabled = false;
            numMsx.ValueChanged += delegate { UpdatePlan(); };
            Grid.SetColumn(numMsx, 0);
            msxRow.Children.Add(numMsx);

            TextBlock numText = new TextBlock();
            numText.Text = "MiB  (range " + Planner.MinMsxMiB + "-" + Planner.MaxMsxMiB + ")\n" +
                "Rebuilds FAT32 with ROM, CAS, DSK,\nUTILES, SYSBIOS, LOCALDISK and\nREADME.TXT/LEEME.TXT.";
            numText.FontSize = 12;
            numText.TextWrapping = TextWrapping.Wrap;
            numText.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(numText, 1);
            msxRow.Children.Add(numText);
            msxPanel.Children.Add(msxRow);

            lblBaseInfo = new TextBlock();
            lblBaseInfo.Text = "Unchecked: builds default MSXMEDIA FAT32 with bundled files.";
            lblBaseInfo.Foreground = DimBrush;
            lblBaseInfo.FontSize = 11;
            lblBaseInfo.TextWrapping = TextWrapping.Wrap;
            msxPanel.Children.Add(lblBaseInfo);
            Control msxGroup = Group("MSXMEDIA partition (FAT32)", msxPanel);
            Grid.SetColumn(msxGroup, 0);
            opts.Children.Add(msxGroup);

            StackPanel persistPanel = new StackPanel();
            persistPanel.Spacing = 6;
            chkPersist = new CheckBox();
            chkPersist.Content = "Persistent system (adds 30% ext2 partition)";
            chkPersist.Click += delegate { OnOptionsChanged(); };
            persistPanel.Children.Add(chkPersist);
            lblPersistInfo = new TextBlock();
            lblPersistInfo.Text = "Adds an ext2 partition named 'msxpersistence', sized to 30% of the space left after MSXMEDIA (rounded down to MiB), containing /persistence.conf -> '/ union'.";
            lblPersistInfo.FontSize = 12;
            lblPersistInfo.TextWrapping = TextWrapping.Wrap;
            persistPanel.Children.Add(lblPersistInfo);
            Control persistGroup = Group("Persistence (optional ext2 partition)", persistPanel);
            Grid.SetColumn(persistGroup, 2);
            opts.Children.Add(persistGroup);

            Grid.SetRow(opts, 2);
            root.Children.Add(opts);

            // Layout preview
            lblSummary = new SelectableTextBlock();
            lblSummary.Text = "";
            lblSummary.FontFamily = MonoFont;
            lblSummary.FontSize = 12;
            lblSummary.TextWrapping = TextWrapping.NoWrap;
            ScrollViewer previewScroll = new ScrollViewer();
            previewScroll.Content = lblSummary;
            previewScroll.Height = 140;
            previewScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            previewScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Control previewGroup = Group("Layout preview", previewScroll);
            previewGroup.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(previewGroup, 3);
            root.Children.Add(previewGroup);

            // Progress
            progress = new ProgressBar();
            progress.Minimum = 0;
            progress.Maximum = 100;
            progress.Value = 0;
            progress.Height = 18;
            Grid.SetRow(progress, 4);
            root.Children.Add(progress);

            // Status
            lblStatus = new TextBlock();
            lblStatus.Text = "Ready.";
            lblStatus.FontSize = 12;
            lblStatus.TextTrimming = TextTrimming.CharacterEllipsis;
            lblStatus.Margin = new Thickness(0, 4, 0, 4);
            Grid.SetRow(lblStatus, 5);
            root.Children.Add(lblStatus);

            // Log
            txtLog = new TextBox();
            txtLog.IsReadOnly = true;
            txtLog.AcceptsReturn = true;
            txtLog.TextWrapping = TextWrapping.NoWrap;
            txtLog.FontFamily = MonoFont;
            txtLog.FontSize = 12;
            txtLog.MinHeight = 80;
            txtLog.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            txtLog.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            Grid.SetRow(txtLog, 6);
            root.Children.Add(txtLog);

            // Buttons
            Grid buttons = new Grid();
            buttons.ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto");
            buttons.Margin = new Thickness(0, 8, 0, 0);
            btnStart = new Button();
            btnStart.Content = "START";
            btnStart.FontWeight = FontWeight.Bold;
            btnStart.MinWidth = 180;
            btnStart.Height = 36;
            btnStart.Classes.Add("accent");
            btnStart.Click += OnStartClicked;
            Grid.SetColumn(btnStart, 0);
            buttons.Children.Add(btnStart);

            btnCancel = new Button();
            btnCancel.Content = "Cancel";
            btnCancel.MinWidth = 110;
            btnCancel.Height = 36;
            btnCancel.Margin = new Thickness(8, 0, 0, 0);
            btnCancel.IsEnabled = false;
            btnCancel.Click += delegate { OnCancelClicked(); };
            Grid.SetColumn(btnCancel, 1);
            buttons.Children.Add(btnCancel);

            btnOpen = new Button();
            btnOpen.Content = "Open MSXMEDIA";
            btnOpen.MinWidth = 160;
            btnOpen.Height = 36;
            btnOpen.IsEnabled = false;
            btnOpen.Click += delegate { OnOpenClicked(); };
            Grid.SetColumn(btnOpen, 3);
            buttons.Children.Add(btnOpen);
            Grid.SetRow(buttons, 7);
            root.Children.Add(buttons);

            Content = root;
        }

        // ---------- image / disks ----------

        private void LoadImage()
        {
            string envPath = Environment.GetEnvironmentVariable("MSXSTALLER_IMAGE");
            if (!string.IsNullOrEmpty(envPath))
            {
                try
                {
                    image = new ExternalImageSource(envPath);
                    layout = ImageLayout.Read(image);
                    imageOverridePath = envPath;
                    imageError = "";
                    return;
                }
                catch (Exception ex)
                {
                    imageError = "Cannot use image " + envPath + ": " + ex.Message;
                    try { if (image != null) image.Dispose(); } catch { }
                    image = null;
                    layout = null;
                    return;
                }
            }
            try
            {
                image = EmbeddedImageSource.TryOpen();
                if (image == null)
                {
                    imageError = "No embedded " + EmbeddedImageSource.ImageFileName +
                        " found in this executable (missing MSXCORE-IMG-V1 footer).";
                    return;
                }
                layout = ImageLayout.Read(image);
                imageError = "";
            }
            catch (Exception ex)
            {
                imageError = "Cannot use embedded image: " + ex.Message;
                if (image != null)
                {
                    try { image.Dispose(); } catch { }
                    image = null;
                    layout = null;
                }
            }
        }

        private static string DiskSignature(List<DiskInfo> list)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                DiskInfo d = list[i];
                sb.Append(d.DevicePath).Append("|").Append(d.Model).Append("|").Append(d.SizeBytes).Append("|")
                  .Append(d.BusType).Append("|").Append(d.PartitionStyle).Append("|")
                  .Append(d.IsSystem ? '1' : '0').Append(d.IsBoot ? '1' : '0')
                  .Append(d.IsReadOnly ? '1' : '0').Append(d.IsOffline ? '1' : '0').Append(d.IsRemovable ? '1' : '0').Append("|");
                for (int j = 0; j < d.Partitions.Count; j++)
                {
                    PartitionInfo p = d.Partitions[j];
                    sb.Append(p.PartitionNumber).Append(':').Append(p.DeviceName).Append(':').Append(p.MountPoint).Append(':')
                      .Append(p.Label).Append(':').Append(p.FileSystem).Append(':').Append(p.Size).Append(':').Append(p.Offset).Append(',');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private void PollDisks()
        {
            if (running) return;
            List<DiskInfo> fresh;
            try { fresh = DiskEnumerator.ListDisks(); }
            catch { return; }
            if (DiskSignature(fresh) == DiskSignature(disks)) return;
            DiskInfo sel = GetSelectedDisk();
            string selPath = sel != null ? sel.DevicePath : "";
            disks = fresh;
            FillDiskList(selPath);
        }

        private void ManualRefresh()
        {
            if (running) return;
            DiskInfo sel = GetSelectedDisk();
            string selPath = sel != null ? sel.DevicePath : "";
            try
            {
                disks = DiskEnumerator.ListDisks();
                FillDiskList(selPath);
                AppendLog("Devices refreshed: " + disks.Count.ToString(CultureInfo.InvariantCulture) + " disk(s) found.");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR listing disks: " + ex.Message);
                _ = Dialogs.Info(this, Title, "Cannot enumerate disks:\n\n" + ex.Message, true);
            }
        }

        private void FillDiskList(string selectDevicePath)
        {
            updatingUi = true;
            try
            {
                lvDisks.Items.Clear();
                int selectedIndex = -1;
                int idx = 0;
                for (int i = 0; i < disks.Count; i++)
                {
                    DiskInfo d = disks[i];
                    string model = d.ModelText;
                    if (d.IsProtected) model += "  [SYSTEM - PROTECTED]";
                    string type = d.TypeText;
                    if (d.IsReadOnly) type += " / read-only";
                    if (d.IsOffline) type += " / offline";
                    bool selectable = d.IsWritable && (d.IsUsb || allowInternal);
                    IBrush fg = d.IsProtected ? DangerBrush : (selectable ? null : DimBrush);

                    string[] cells = new string[] {
                        "Disk " + d.Number.ToString(CultureInfo.InvariantCulture),
                        model,
                        Util.FormatBytes((double)d.SizeBytes),
                        type,
                        d.VolumesText
                    };
                    ListBoxItem item = new ListBoxItem();
                    item.Padding = new Thickness(1);
                    item.Tag = d;
                    item.Content = MakeRow(cells, fg, false);
                    if (fg != null) item.Foreground = fg;
                    ToolTip.SetTip(item, "Disk " + d.Number.ToString(CultureInfo.InvariantCulture) + ": " + d.DevicePath + " - " + d.ModelText + "\n" +
                        "Size: " + Util.FormatBytes((double)d.SizeBytes) + "\n" +
                        "Bus: " + d.TypeText + "\n" +
                        "Partitions: " + d.AllPartitionsText);
                    lvDisks.Items.Add(item);
                    if (selectable && d.DevicePath == selectDevicePath) selectedIndex = idx;
                    idx++;
                }
                if (selectedIndex >= 0) lvDisks.SelectedIndex = selectedIndex;
            }
            finally
            {
                updatingUi = false;
            }
            UpdatePlan();
        }

        private DiskInfo GetSelectedDisk()
        {
            ListBoxItem item = lvDisks.SelectedItem as ListBoxItem;
            if (item == null) return null;
            return item.Tag as DiskInfo;
        }

        private void ClearSelection()
        {
            updatingUi = true;
            try { lvDisks.SelectedIndex = -1; }
            finally { updatingUi = false; }
        }

        private void OnDiskSelectionChanged()
        {
            if (updatingUi) return;
            DiskInfo d = GetSelectedDisk();
            if (d == null)
            {
                UpdatePlan();
                return;
            }
            if (d.IsProtected)
            {
                ClearSelection();
                lblStatus.Text = "Disk " + d.DevicePath + " is the system/boot disk and can never be selected.";
                UpdatePlan();
                return;
            }
            if (!d.IsWritable)
            {
                ClearSelection();
                lblStatus.Text = "Disk " + d.DevicePath + " is read-only, offline or has no media and cannot be selected.";
                UpdatePlan();
                return;
            }
            if (!d.IsUsb && !allowInternal)
            {
                ClearSelection();
                lblStatus.Text = "Internal disks are disabled. Tick 'Allow internal disks' to enable Disk " + d.DevicePath + ".";
                UpdatePlan();
                return;
            }
            lblStatus.Text = "Selected Disk " + d.Number.ToString(CultureInfo.InvariantCulture) + " (" + d.DevicePath + ", " +
                d.ModelText + ", " + Util.FormatBytes((double)d.SizeBytes) + ").";
            UpdatePlan();
        }

        private async void OnInternalClick(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (updatingUi) return;
            bool want = chkInternal.IsChecked == true;
            if (want)
            {
                bool yes = await Dialogs.Confirm(this, "WARNING: internal disks",
                    "Enabling internal disks allows writing to fixed drives (SATA, NVMe, eMMC, virtual disks).\n\n" +
                    "ALL partitions, files and operating systems on the selected disk will be PERMANENTLY ERASED.\n" +
                    "The system/boot disk is always blocked, but every other internal disk becomes selectable.\n\n" +
                    "Do you really want to enable internal disks?",
                    "Yes", "No", true);
                if (!yes)
                {
                    updatingUi = true;
                    chkInternal.IsChecked = false;
                    updatingUi = false;
                }
            }
            allowInternal = chkInternal.IsChecked == true;
            AppendLog(allowInternal ? "Internal disks ENABLED by user." : "Internal disks disabled.");
            DiskInfo sel = GetSelectedDisk();
            FillDiskList(sel != null ? sel.DevicePath : "");
        }

        private void OnOptionsChanged()
        {
            if (updatingUi) return;
            numMsx.IsEnabled = chkCustomMsx.IsChecked == true;
            UpdatePlan();
        }

        private WriteOptions BuildOptions()
        {
            WriteOptions opt = new WriteOptions();
            opt.CustomMsx = chkCustomMsx.IsChecked == true;
            opt.MsxMiB = (int)(numMsx.Value ?? 2048m);
            opt.Persistence = chkPersist.IsChecked == true;
            return opt;
        }

        private void UpdatePlan()
        {
            if (updatingUi || running) return;
            DiskInfo sel = GetSelectedDisk();
            WriteOptions opt = BuildOptions();
            WritePlan plan = null;
            string error = null;

            if (image == null || layout == null)
                error = imageError.Length > 0 ? imageError : "Embedded image is not available.";
            else if (sel == null)
                error = "Select a writable target device.";

            if (error == null)
            {
                plan = Planner.Compute(layout, (long)sel.SizeBytes, opt);
                if (!plan.Valid) error = plan.Error;
            }

            StringBuilder sb = new StringBuilder();
            if (image != null && layout != null)
            {
                string hash = image.Sha256Hex ?? "";
                if (hash.Length > 16) hash = hash.Substring(0, 16) + "...";
                sb.AppendLine("Image  : " + EmbeddedImageSource.ImageFileName + (image.Sha256Hex.Length > 0 ? " (ISO/EFI slice, " : " (external, ISO/EFI slice, ") +
                    Util.FormatBytes(layout.ImageBytes) + (hash.Length > 0 ? ", SHA-256 " + hash : "") + ")");
            }
            else
            {
                sb.AppendLine("Image  : " + (imageError.Length > 0 ? imageError : "not available"));
            }
            if (sel == null)
            {
                sb.AppendLine("Target : (no writable device selected)");
            }
            else
            {
                sb.AppendLine("Target : Disk " + sel.Number.ToString(CultureInfo.InvariantCulture) + " - " + sel.DevicePath + " - " + sel.ModelText +
                    " (" + Util.FormatBytes((double)sel.SizeBytes) + ", " + sel.TypeText + ")");
            }
            if (plan != null && plan.Valid && layout != null)
            {
                sb.AppendLine("ISO/EFI: " + Util.FormatMiB(plan.IsoMiB) + "  (BIOS + UEFI, copied from image)");
                sb.AppendLine("MSXMEDIA: " + Util.FormatMiB(plan.MsxMiB) + "  (" +
                    (plan.RebuildMsx ? (opt.CustomMsx ? "custom size, " : "default size, ") : "") +
                    "rebuilt FAT32 with ROM/CAS/DSK/UTILES/SYSBIOS/LOCALDISK/README.TXT/LEEME.TXT)");
                if (plan.PersistSectors > 0)
                    sb.AppendLine("Persist: " + Util.FormatMiB(plan.PersistMiB) + "  (ext2 'msxpersistence', 30% of free space after MSXMEDIA, /persistence.conf -> / union)");
                else
                    sb.AppendLine("Persist: disabled");
                double unused = plan.DiskMiB - plan.TotalUsedMiB;
                if (unused < 0) unused = 0;
                sb.AppendLine("Layout : " + Util.FormatMiB(plan.TotalUsedMiB) + " used of " + Util.FormatMiB(plan.DiskMiB) +
                    "  (" + Util.FormatMiB(unused) + " unallocated)");
            }
            if (error != null)
            {
                sb.AppendLine("Problem: " + error);
            }
            else
            {
                sb.AppendLine("Status : Ready. Click START to erase the selected disk and write the layout.");
                if (sel != null && !sel.IsUsb)
                    sb.AppendLine("WARNING: Disk " + sel.Number.ToString(CultureInfo.InvariantCulture) + " is an INTERNAL disk. All its data will be destroyed.");
            }
            lblSummary.Text = sb.ToString();
            if (error != null) lblSummary.Foreground = DangerBrush;
            else lblSummary.ClearValue(TextBlock.ForegroundProperty);

            if (chkCustomMsx.IsChecked == true)
                lblBaseInfo.Text = "Checked: rebuilds MSXMEDIA FAT32 at the selected size.";
            else
                lblBaseInfo.Text = "Unchecked: builds default MSXMEDIA FAT32 with bundled files.";
            if (opt.Persistence && plan != null && plan.Valid)
            {
                lblPersistInfo.Text = "Adds an ext2 partition named 'msxpersistence' of " + Util.FormatMiB(plan.PersistMiB) +
                    " = 30% of the space left after MSXMEDIA (rounded down to MiB). Contains /persistence.conf -> '/ union'.";
            }
            else
            {
                lblPersistInfo.Text = "Adds an ext2 partition named 'msxpersistence', sized to 30% of the space left after MSXMEDIA (rounded down to MiB), containing /persistence.conf -> '/ union'.";
            }
            btnStart.IsEnabled = error == null && sel != null && image != null && layout != null;
        }

        private void AppendLog(string msg)
        {
            try
            {
                string line = "[" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "] " + msg;
                string cur = txtLog.Text ?? "";
                if (cur.Length > 0) cur += "\n";
                txtLog.Text = cur + line;
                txtLog.CaretIndex = txtLog.Text.Length;
            }
            catch { }
        }

        // ---------- write flow ----------

        private async void OnStartClicked(object sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (running) return;
            DiskInfo sel = GetSelectedDisk();
            if (sel == null || image == null || layout == null) return;
            WriteOptions opt = BuildOptions();
            WritePlan plan = Planner.Compute(layout, (long)sel.SizeBytes, opt);
            if (!plan.Valid)
            {
                await Dialogs.Info(this, Title, plan.Error, true);
                UpdatePlan();
                return;
            }

            StringBuilder msg = new StringBuilder();
            msg.AppendLine("WARNING: ALL DATA ON THE SELECTED DISK WILL BE PERMANENTLY ERASED!");
            msg.AppendLine();
            msg.AppendLine("Target disk : Disk " + sel.Number.ToString(CultureInfo.InvariantCulture) + " - " + sel.DevicePath + " (" + sel.ModelText + ")");
            msg.AppendLine("Capacity    : " + Util.FormatBytes((double)sel.SizeBytes));
            msg.AppendLine("Bus / type  : " + sel.TypeText + (sel.IsUsb ? " (removable)" : " (INTERNAL DISK)"));
            msg.AppendLine("Partitions  : " + sel.AllPartitionsText);
            msg.AppendLine();
            msg.AppendLine("Layout to write:");
            msg.AppendLine("  ISO / EFI area : " + Util.FormatMiB(plan.IsoMiB) + " (BIOS + UEFI)");
            msg.AppendLine("  MSXMEDIA       : " + Util.FormatMiB(plan.MsxMiB) + " (rebuilt FAT32 with bundled files)");
            if (plan.PersistSectors > 0)
                msg.AppendLine("  Persistence    : " + Util.FormatMiB(plan.PersistMiB) + " (ext2, /persistence.conf -> / union)");
            else
                msg.AppendLine("  Persistence    : none");
            msg.AppendLine("  Total used     : " + Util.FormatMiB(plan.TotalUsedMiB) + " of " + Util.FormatMiB(plan.DiskMiB));
            msg.AppendLine();
            if (!sel.IsUsb)
            {
                msg.AppendLine("You enabled INTERNAL disks. This will destroy the whole internal drive,");
                msg.AppendLine("including any operating system and partitions on it. Make a backup first.");
                msg.AppendLine();
            }
            msg.AppendLine("This cannot be undone. Continue?");
            bool ok = await Dialogs.Confirm(this, "Confirm destructive write", msg.ToString(), "Yes", "No", true);
            if (!ok) return;

            if (!sel.IsUsb)
            {
                bool ok2 = await Dialogs.Confirm(this, "Internal disk - final confirmation",
                    "FINAL CONFIRMATION\n\n" +
                    "Disk " + sel.DevicePath + " is an INTERNAL disk (" + sel.ModelText + ").\n" +
                    "Writing " + EmbeddedImageSource.ProductName + " will effectively wipe this drive.\n\n" +
                    "Are you absolutely sure you want to continue?",
                    "Yes", "No", true);
                if (!ok2) return;
            }

            StartWrite(sel, opt);
        }

        private static string FindInPath(string exe)
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = path.Split(new char[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < dirs.Length; i++)
            {
                try
                {
                    string p = Path.Combine(dirs[i], exe);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private static string ShellQuote(string s)
        {
            if (string.IsNullOrEmpty(s)) return "''";
            if (s.IndexOfAny(new char[] { ' ', '\t', '\n', '"', '\'', '\\', '$', '`' }) < 0) return s;
            return "'" + s.Replace("'", "'\"'\"'") + "'";
        }

        private static string SelfPath()
        {
            string appImage = Environment.GetEnvironmentVariable("APPIMAGE");
            if (!string.IsNullOrEmpty(appImage) && File.Exists(appImage)) return appImage;
            string p = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            return null;
        }

        private static void GetMountIdentity(out string userName, out int uid, out int gid)
        {
            userName = Environment.UserName;
            uid = LibC.GetUid();
            gid = LibC.GetGid();
            string su = Environment.GetEnvironmentVariable("SUDO_USER");
            string suid = Environment.GetEnvironmentVariable("SUDO_UID");
            string sgid = Environment.GetEnvironmentVariable("SUDO_GID");
            int parsed;
            if (!string.IsNullOrEmpty(su) && !string.IsNullOrEmpty(suid) && int.TryParse(suid, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed >= 0)
            {
                userName = su;
                uid = parsed;
                if (!string.IsNullOrEmpty(sgid) && int.TryParse(sgid, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed >= 0)
                    gid = parsed;
            }
        }

        private ProcessStartInfo BuildElevatedStartInfo(List<string> cli)
        {
            string self = SelfPath();
            if (string.IsNullOrEmpty(self))
                throw new InvalidOperationException("Cannot locate the application executable for elevation.");

            if (LibC.GetEuid() == 0)
            {
                ProcessStartInfo direct = new ProcessStartInfo(self);
                direct.UseShellExecute = false;
                direct.RedirectStandardOutput = true;
                direct.RedirectStandardError = true;
                direct.CreateNoWindow = true;
                for (int i = 0; i < cli.Count; i++) direct.ArgumentList.Add(cli[i]);
                return direct;
            }

            string pkexec = FindInPath("pkexec");
            if (pkexec == null)
            {
                StringBuilder cmd = new StringBuilder();
                for (int i = 0; i < cli.Count; i++) cmd.Append(' ').Append(ShellQuote(cli[i]));
                throw new InvalidOperationException("pkexec (polkit) was not found, so the GUI cannot request administrator rights.\n\n" +
                    "Run the write from a terminal with:\n\nsudo " + ShellQuote(self) + cmd.ToString());
            }
            string envExe = FindInPath("env");
            if (envExe == null) envExe = "/usr/bin/env";

            ProcessStartInfo psi = new ProcessStartInfo(pkexec);
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.ArgumentList.Add(envExe);
            PassEnv(psi, "DISPLAY");
            PassEnv(psi, "WAYLAND_DISPLAY");
            PassEnv(psi, "XDG_RUNTIME_DIR");
            PassEnv(psi, "XDG_SESSION_TYPE");
            PassEnv(psi, "XDG_CURRENT_DESKTOP");
            string xauth = Environment.GetEnvironmentVariable("XAUTHORITY");
            if (string.IsNullOrEmpty(xauth))
            {
                string home = Environment.GetEnvironmentVariable("HOME");
                if (!string.IsNullOrEmpty(home))
                {
                    string candidate = Path.Combine(home, ".Xauthority");
                    if (File.Exists(candidate)) xauth = candidate;
                }
            }
            if (!string.IsNullOrEmpty(xauth)) psi.ArgumentList.Add("XAUTHORITY=" + xauth);
            psi.ArgumentList.Add(self);
            for (int i = 0; i < cli.Count; i++) psi.ArgumentList.Add(cli[i]);
            return psi;
        }

        private static void PassEnv(ProcessStartInfo psi, string name)
        {
            string v = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(v)) psi.ArgumentList.Add(name + "=" + v);
        }

        private void StartWrite(DiskInfo sel, WriteOptions opt)
        {
            running = true;
            resultKind = null;
            resultError = "";
            resultPart = "";
            resultMount = "";
            msxMount = "";
            msxPartition = "";
            lastProgressMessage = "";
            stderrLines.Clear();
            btnOpen.IsEnabled = false;
            progress.Value = 0;
            lblStatus.Text = "Starting...";
            txtLog.Text = "";
            SetControlsForRunning(true);
            AppendLog("Starting write to " + sel.DevicePath + " (" + sel.ModelText + ")...");

            cancelFile = Path.Combine(Path.GetTempPath(), "msxcore-cancel-" + Guid.NewGuid().ToString("N") + ".txt");
            try { if (File.Exists(cancelFile)) File.Delete(cancelFile); } catch { }

            string user; int uid; int gid;
            GetMountIdentity(out user, out uid, out gid);

            List<string> cli = new List<string>();
            cli.Add("--write-disk");
            cli.Add(sel.DevicePath);
            if (opt.CustomMsx)
            {
                cli.Add("--msx-mib");
                cli.Add(opt.MsxMiB.ToString(CultureInfo.InvariantCulture));
            }
            if (opt.Persistence) cli.Add("--persist");
            if (!sel.IsUsb) cli.Add("--allow-internal");
            cli.Add("--expect-bytes");
            cli.Add(sel.SizeBytes.ToString(CultureInfo.InvariantCulture));
            cli.Add("--progress-machine");
            cli.Add("--cancel-file");
            cli.Add(cancelFile);
            cli.Add("--mount-user");
            cli.Add(user);
            cli.Add("--mount-uid");
            cli.Add(uid.ToString(CultureInfo.InvariantCulture));
            cli.Add("--mount-gid");
            cli.Add(gid.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(imageOverridePath))
            {
                cli.Add("--image");
                cli.Add(imageOverridePath);
            }

            try
            {
                ProcessStartInfo psi = BuildElevatedStartInfo(cli);
                Process p = new Process();
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    string line = e.Data;
                    Dispatcher.UIThread.Post(delegate { HandleMachineLine(line); });
                };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (stderrLines) stderrLines.Add(e.Data);
                };
                p.Start();
                currentProcess = p;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                Task.Run(async delegate
                {
                    try { await p.WaitForExitAsync(); } catch { }
                    try { p.WaitForExit(); } catch { }
                    int code = -1;
                    try { code = p.ExitCode; } catch { }
                    Dispatcher.UIThread.Post(delegate { OnWriteProcessExited(p, code); });
                });
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                _ = FinishWriteAsync(sel, "ERROR", ex.Message);
            }
        }

        private void SetControlsForRunning(bool r)
        {
            btnStart.IsEnabled = !r;
            btnCancel.IsEnabled = r;
            btnRefresh.IsEnabled = !r;
            lvDisks.IsEnabled = !r;
            chkInternal.IsEnabled = !r;
            chkCustomMsx.IsEnabled = !r;
            numMsx.IsEnabled = !r && chkCustomMsx.IsChecked == true;
            chkPersist.IsEnabled = !r;
            chkInternal.IsEnabled = !r;
        }

        private void HandleMachineLine(string line)
        {
            if (!running) return;
            if (line.StartsWith("PROGRESS\t", StringComparison.Ordinal))
            {
                string[] parts = line.Split(new char[] { '\t' }, 3);
                int pct = 0;
                if (parts.Length >= 3) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out pct);
                string msg = parts.Length >= 3 ? parts[2] : "";
                PostProgress(pct, msg);
            }
            else if (line.StartsWith("LOG\t", StringComparison.Ordinal))
            {
                AppendLog(line.Substring(4));
            }
            else if (line.StartsWith("RESULT\t", StringComparison.Ordinal))
            {
                string[] parts = line.Split('\t');
                string kind = parts.Length > 1 ? parts[1] : "ERROR";
                if (kind == "OK")
                {
                    resultKind = "OK";
                    resultPart = parts.Length > 2 ? parts[2] : "";
                    resultMount = parts.Length > 3 ? parts[3] : "";
                }
                else if (resultKind == null)
                {
                    resultKind = kind;
                    resultError = parts.Length > 2 ? parts[2] : "Unknown error";
                }
            }
            else if (line.StartsWith("Target:", StringComparison.Ordinal) || line.StartsWith("Partitions", StringComparison.Ordinal) ||
                     line.StartsWith("Image:", StringComparison.Ordinal))
            {
                AppendLog(line);
            }
            else if (line.Length > 0)
            {
                AppendLog(line);
            }
        }

        private void PostProgress(int pct, string text)
        {
            int v = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
            progress.Value = v;
            lblStatus.Text = text;
            if (text != lastProgressMessage)
            {
                lastProgressMessage = text;
                AppendLog(text);
            }
        }

        private void OnWriteProcessExited(Process p, int code)
        {
            if (!running) return;
            try { if (currentProcess == p) currentProcess = null; } catch { }
            try { if (cancelFile.Length > 0 && File.Exists(cancelFile)) File.Delete(cancelFile); } catch { }

            DiskInfo sel = GetSelectedDisk();
            if (resultKind == "OK")
            {
                _ = FinishWriteAsync(sel, "OK", "");
                return;
            }
            if (resultKind == "CANCELLED")
            {
                _ = FinishWriteAsync(sel, "CANCELLED", resultError);
                return;
            }
            string err = resultError;
            string stderr;
            lock (stderrLines) stderr = string.Join("\n", stderrLines).Trim();
            if (string.IsNullOrEmpty(err))
            {
                bool elevationProblem = code == 126 || code == 127 ||
                    stderr.IndexOf("Error executing command", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    stderr.IndexOf("dismissed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    stderr.IndexOf("Not authorized", StringComparison.OrdinalIgnoreCase) >= 0;
                if (elevationProblem)
                    err = "Elevation failed or was cancelled" + (stderr.Length > 0 ? ": " + stderr : " (exit code " + code + ")");
                else
                    err = "Write helper exited with code " + code + (stderr.Length > 0 ? ": " + stderr : "");
            }
            _ = FinishWriteAsync(sel, "ERROR", err);
        }

        private async Task FinishWriteAsync(DiskInfo sel, string kind, string error)
        {
            running = false;
            SetControlsForRunning(false);
            if (kind == "OK")
            {
                msxMount = resultMount;
                msxPartition = resultPart;
                progress.Value = 100;
                string where = msxMount.Length > 0 ? msxMount : msxPartition;
                lblStatus.Text = "Done. MSXMEDIA is available at " + where;
                AppendLog("SUCCESS: " + EmbeddedImageSource.ProductName + " written to " + (sel != null ? sel.DevicePath : "disk") + ". MSXMEDIA: " + where);
                btnOpen.IsEnabled = msxMount.Length > 0 && Directory.Exists(msxMount);
                string selPath = sel != null ? sel.DevicePath : "";
                try { disks = DiskEnumerator.ListDisks(); FillDiskList(selPath); } catch { UpdatePlan(); }
                if (!running) btnStart.IsEnabled = btnStart.IsEnabled && !(GetSelectedDisk() == null);
                StringBuilder msg = new StringBuilder();
                msg.AppendLine(EmbeddedImageSource.ProductName + " was written successfully.");
                msg.AppendLine();
                msg.AppendLine("Target disk : Disk " + (sel != null ? sel.Number.ToString(CultureInfo.InvariantCulture) + " - " + sel.DevicePath + " (" + sel.ModelText + ")" : ""));
                if (msxMount.Length > 0)
                    msg.AppendLine("MSXMEDIA    : " + msxMount);
                else if (msxPartition.Length > 0)
                    msg.AppendLine("MSXMEDIA    : " + msxPartition + " (partition ready; mount it to copy files)");
                else
                    msg.AppendLine("MSXMEDIA    : written (partition node not visible yet)");
                msg.AppendLine();
                msg.Append("You can copy ROM/CAS/DSK files into MSXMEDIA, or boot the PC from this device (BIOS or UEFI with Secure Boot disabled).");
                await Dialogs.Info(this, Title, msg.ToString(), false);
            }
            else if (kind == "CANCELLED")
            {
                lblStatus.Text = "Cancelled - target disk is incomplete!";
                AppendLog("CANCELLED: write stopped by user. The target disk is INCOMPLETE and must be rewritten.");
                try { disks = DiskEnumerator.ListDisks(); FillDiskList(sel != null ? sel.DevicePath : ""); } catch { UpdatePlan(); }
                await Dialogs.Info(this, Title,
                    "The write was cancelled.\n\nThe target disk is now INCOMPLETE and cannot be used until the write is completed again.", true);
                UpdatePlan();
            }
            else
            {
                lblStatus.Text = "FAILED: " + error;
                AppendLog("ERROR: " + error);
                try { disks = DiskEnumerator.ListDisks(); FillDiskList(sel != null ? sel.DevicePath : ""); } catch { UpdatePlan(); }
                await Dialogs.Info(this, Title, "Installation failed:\n\n" + error, true);
                UpdatePlan();
            }
        }

        private void OnCancelClicked()
        {
            if (!running) return;
            btnCancel.IsEnabled = false;
            lblStatus.Text = "Cancelling - stopping after current operation...";
            AppendLog("Cancel requested by user...");
            try
            {
                if (cancelFile.Length > 0) File.WriteAllText(cancelFile, "cancel");
            }
            catch (Exception ex)
            {
                AppendLog("Warning: cannot signal cancel: " + ex.Message);
            }
        }

        private void OnOpenClicked()
        {
            if (string.IsNullOrEmpty(msxMount))
            {
                _ = Dialogs.Info(this, Title, "MSXMEDIA is not mounted right now.\n\n" +
                    (msxPartition.Length > 0 ? "Partition: " + msxPartition + "\nMount it with your file manager or udisksctl to copy files." : "Write the device again."), false);
                return;
            }
            if (!Directory.Exists(msxMount))
            {
                _ = Dialogs.Info(this, Title, "MSXMEDIA (" + msxMount + ") is not accessible right now. Reconnect the device or write it again.", true);
                return;
            }
            try
            {
                string opener = FindInPath("xdg-open");
                if (opener == null)
                {
                    _ = Dialogs.Info(this, Title, "xdg-open was not found. Open this folder manually:\n\n" + msxMount, false);
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo(opener);
                psi.UseShellExecute = false;
                psi.ArgumentList.Add(msxMount);
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                _ = Dialogs.Info(this, Title, "Cannot open " + msxMount + ":\n\n" + ex.Message, true);
            }
        }

        private void OnWindowClosing(object sender, WindowClosingEventArgs e)
        {
            if (running)
            {
                e.Cancel = true;
                _ = Dialogs.Info(this, Title, "A write is in progress. Please wait for it to finish or press Cancel.", false);
                return;
            }
            pollTimer.Stop();
            if (image != null)
            {
                try { image.Dispose(); } catch { }
                image = null;
            }
        }
    }
}
