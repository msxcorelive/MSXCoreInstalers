using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MSXCore.WinStaller
{
    internal sealed class MainForm : Form
    {
        private EmbeddedImageSource image;
        private ImageLayout layout;
        private string imageError = "";
        private List<DiskInfo> disks = new List<DiskInfo>();
        private bool allowInternal;
        private bool updatingUi;
        private bool running;
        private volatile bool cancelRequested;
        private string msxDriveLetter;
        private string lastProgressMessage = "";

        private ListView lvDisks;
        private CheckBox chkInternal;
        private CheckBox chkCustomMsx;
        private CheckBox chkPersist;
        private NumericUpDown numMsx;
        private Label lblBaseInfo;
        private Label lblPersistInfo;
        private Label lblSummary;
        private Label lblStatus;
        private ProgressBar progress;
        private TextBox txtLog;
        private Button btnStart;
        private Button btnCancel;
        private Button btnRefresh;
        private Button btnOpen;
        private System.Windows.Forms.Timer pollTimer;

        public MainForm()
        {
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(EmbeddedImageSource.ProcessPath()); } catch { }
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
            FillDiskList(-1);
            if (image == null)
                AppendLog("ERROR: " + imageError);
            else
                AppendLog("Embedded ISO/EFI slice ready: " + Util.FormatBytes(layout.ImageBytes) + " (SHA-256 " + image.Sha256Hex + ")");
            AppendLog("Detected " + disks.Count.ToString(CultureInfo.InvariantCulture) + " disk(s).");
            pollTimer = new System.Windows.Forms.Timer();
            pollTimer.Interval = 3000;
            pollTimer.Tick += delegate { PollDisks(); };
            pollTimer.Start();
            UpdatePlan();
        }

        private void InitializeUi()
        {
            SuspendLayout();
            Text = "MSXCore WinStaller (" + EmbeddedImageSource.Architecture + ")";
            ClientSize = new Size(820, 748);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = SystemColors.Control;

            Label lblTitle = new Label();
            lblTitle.Text = "MSXCore WinStaller (" + EmbeddedImageSource.Architecture + ") - write " + EmbeddedImageSource.ProductName + " to a USB drive or disk";
            lblTitle.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            lblTitle.AutoSize = false;
            lblTitle.Location = new Point(12, 10);
            lblTitle.Size = new Size(796, 26);
            Controls.Add(lblTitle);

            GroupBox grpTarget = new GroupBox();
            grpTarget.Text = "Target device";
            grpTarget.Location = new Point(12, 42);
            grpTarget.Size = new Size(796, 240);
            Controls.Add(grpTarget);

            lvDisks = new ListView();
            lvDisks.View = View.Details;
            lvDisks.FullRowSelect = true;
            lvDisks.MultiSelect = false;
            lvDisks.HideSelection = false;
            lvDisks.ShowItemToolTips = true;
            lvDisks.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvDisks.Location = new Point(12, 22);
            lvDisks.Size = new Size(772, 172);
            lvDisks.Columns.Add("Disk", 52);
            lvDisks.Columns.Add("Model / device", 260);
            lvDisks.Columns.Add("Size", 80);
            lvDisks.Columns.Add("Type / bus", 150);
            lvDisks.Columns.Add("Drive letters / labels", 206);
            lvDisks.SelectedIndexChanged += delegate { OnDiskSelectionChanged(); };
            grpTarget.Controls.Add(lvDisks);

            chkInternal = new CheckBox();
            chkInternal.Text = "Allow internal disks (SATA / NVMe / ATA / virtual) - ALL DATA WILL BE DESTROYED";
            chkInternal.ForeColor = Color.Firebrick;
            chkInternal.Location = new Point(12, 204);
            chkInternal.Size = new Size(640, 22);
            chkInternal.CheckedChanged += delegate { OnInternalCheckedChanged(); };
            grpTarget.Controls.Add(chkInternal);

            btnRefresh = new Button();
            btnRefresh.Text = "Refresh devices";
            btnRefresh.Location = new Point(670, 200);
            btnRefresh.Size = new Size(114, 27);
            btnRefresh.Click += delegate { ManualRefresh(); };
            grpTarget.Controls.Add(btnRefresh);

            GroupBox grpMsx = new GroupBox();
            grpMsx.Text = "MSXMEDIA partition (FAT32)";
            grpMsx.Location = new Point(12, 290);
            grpMsx.Size = new Size(392, 126);
            Controls.Add(grpMsx);

            chkCustomMsx = new CheckBox();
            chkCustomMsx.Text = "Custom MSXMEDIA partition size";
            chkCustomMsx.Location = new Point(12, 22);
            chkCustomMsx.Size = new Size(360, 22);
            chkCustomMsx.CheckedChanged += delegate { OnOptionsChanged(); };
            grpMsx.Controls.Add(chkCustomMsx);

            numMsx = new NumericUpDown();
            numMsx.Minimum = Planner.MinMsxMiB;
            numMsx.Maximum = Planner.MaxMsxMiB;
            numMsx.Value = 2048;
            numMsx.Increment = 256;
            numMsx.DecimalPlaces = 0;
            numMsx.Location = new Point(12, 48);
            numMsx.Size = new Size(92, 24);
            numMsx.Enabled = false;
            numMsx.ValueChanged += delegate { UpdatePlan(); };
            grpMsx.Controls.Add(numMsx);

            Label lblNumUnit = new Label();
            lblNumUnit.Text = "MiB  (range " + Planner.MinMsxMiB + "-" + Planner.MaxMsxMiB + ")\r\nRebuilds FAT32 with ROM, CAS, DSK,\r\nUTILES, SYSBIOS, LOCALDISK and\r\nREADME.TXT/LEEME.TXT.";
            lblNumUnit.Location = new Point(112, 44);
            lblNumUnit.Size = new Size(270, 54);
            grpMsx.Controls.Add(lblNumUnit);

            lblBaseInfo = new Label();
            lblBaseInfo.Text = "Unchecked: builds default MSXMEDIA FAT32 with bundled files.";
            lblBaseInfo.ForeColor = SystemColors.GrayText;
            lblBaseInfo.Location = new Point(12, 100);
            lblBaseInfo.Size = new Size(370, 20);
            grpMsx.Controls.Add(lblBaseInfo);

            GroupBox grpPersist = new GroupBox();
            grpPersist.Text = "Persistence (optional ext2 partition)";
            grpPersist.Location = new Point(412, 290);
            grpPersist.Size = new Size(396, 126);
            Controls.Add(grpPersist);

            chkPersist = new CheckBox();
            chkPersist.Text = "Persistent system (adds 30% ext2 partition)";
            chkPersist.Location = new Point(12, 22);
            chkPersist.Size = new Size(370, 22);
            chkPersist.CheckedChanged += delegate { OnOptionsChanged(); };
            grpPersist.Controls.Add(chkPersist);

            lblPersistInfo = new Label();
            lblPersistInfo.Text = "Adds an ext2 partition named 'msxpersistence', sized to 30% of the space left after MSXMEDIA (rounded down to MiB), containing /persistence.conf -> '/ union'.";
            lblPersistInfo.Location = new Point(12, 48);
            lblPersistInfo.Size = new Size(372, 68);
            grpPersist.Controls.Add(lblPersistInfo);

            GroupBox grpSummary = new GroupBox();
            grpSummary.Text = "Layout preview";
            grpSummary.Location = new Point(12, 424);
            grpSummary.Size = new Size(796, 124);
            Controls.Add(grpSummary);

            lblSummary = new Label();
            lblSummary.Font = new Font("Consolas", 9F);
            lblSummary.Location = new Point(12, 20);
            lblSummary.Size = new Size(772, 96);
            lblSummary.AutoSize = false;
            lblSummary.Text = "";
            grpSummary.Controls.Add(lblSummary);

            progress = new ProgressBar();
            progress.Location = new Point(12, 555);
            progress.Size = new Size(796, 18);
            progress.Minimum = 0;
            progress.Maximum = 100;
            progress.Value = 0;
            Controls.Add(progress);

            lblStatus = new Label();
            lblStatus.Text = "Ready.";
            lblStatus.Location = new Point(12, 576);
            lblStatus.Size = new Size(796, 20);
            lblStatus.AutoEllipsis = true;
            Controls.Add(lblStatus);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Font = new Font("Consolas", 8.5F);
            txtLog.Location = new Point(12, 600);
            txtLog.Size = new Size(796, 100);
            txtLog.BackColor = SystemColors.Window;
            Controls.Add(txtLog);

            btnStart = new Button();
            btnStart.Text = "START";
            btnStart.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnStart.Location = new Point(12, 708);
            btnStart.Size = new Size(180, 32);
            btnStart.Click += delegate { OnStartClicked(); };
            Controls.Add(btnStart);

            btnCancel = new Button();
            btnCancel.Text = "Cancel";
            btnCancel.Location = new Point(200, 708);
            btnCancel.Size = new Size(100, 32);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate { OnCancelClicked(); };
            Controls.Add(btnCancel);

            btnOpen = new Button();
            btnOpen.Text = "Open MSXMEDIA";
            btnOpen.Location = new Point(678, 708);
            btnOpen.Size = new Size(130, 32);
            btnOpen.Enabled = false;
            btnOpen.Click += delegate { OnOpenClicked(); };
            Controls.Add(btnOpen);

            ResumeLayout(false);
            PerformLayout();
            FormClosing += delegate(object s, FormClosingEventArgs e) { HandleFormClosing(e); };
        }

        private void LoadImage()
        {
            try
            {
                image = EmbeddedImageSource.TryOpen();
                if (image == null)
                {
                    imageError = "No embedded " + EmbeddedImageSource.ImageFileName + " found in this executable (missing MSXCORE-IMG-V1 footer).";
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

        private void HandleFormClosing(FormClosingEventArgs e)
        {
            if (running)
            {
                e.Cancel = true;
                MessageBox.Show(this, "A write is in progress. Please wait for it to finish or press Cancel.", "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (pollTimer != null) pollTimer.Stop();
            if (image != null)
            {
                try { image.Dispose(); } catch { }
                image = null;
            }
        }

        private void AppendLog(string msg)
        {
            try
            {
                if (txtLog.TextLength > 0) txtLog.AppendText(Environment.NewLine);
                txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "] " + msg);
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.ScrollToCaret();
            }
            catch { }
        }

        private string DiskSignature(List<DiskInfo> list)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                DiskInfo d = list[i];
                sb.Append(d.Number).Append('|').Append(d.FriendlyName).Append('|').Append(d.Model).Append('|')
                  .Append(d.SizeBytes).Append('|').Append(d.BusType).Append('|').Append(d.PartitionStyle).Append('|')
                  .Append(d.IsSystem ? '1' : '0').Append(d.IsBoot ? '1' : '0').Append(d.IsReadOnly ? '1' : '0').Append(d.IsOffline ? '1' : '0').Append('|');
                for (int j = 0; j < d.Partitions.Count; j++)
                {
                    PartitionInfo p = d.Partitions[j];
                    sb.Append(p.PartitionNumber).Append(':').Append((int)p.DriveLetter).Append(':').Append(p.Label).Append(':')
                      .Append(p.FileSystem).Append(':').Append(p.Size).Append(':').Append(p.Offset).Append(',');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private void PollDisks()
        {
            if (running || !IsHandleCreated) return;
            List<DiskInfo> fresh;
            try { fresh = DiskEnumerator.ListDisks(); }
            catch { return; }
            if (DiskSignature(fresh) == DiskSignature(disks)) return;
            int selected = GetSelectedDiskNumber();
            disks = fresh;
            FillDiskList(selected);
        }

        private void ManualRefresh()
        {
            if (running) return;
            int selected = GetSelectedDiskNumber();
            try
            {
                disks = DiskEnumerator.ListDisks();
                FillDiskList(selected);
                AppendLog("Devices refreshed: " + disks.Count.ToString(CultureInfo.InvariantCulture) + " disk(s) found.");
            }
            catch (Exception ex)
            {
                AppendLog("ERROR listing disks: " + ex.Message);
                MessageBox.Show(this, "Cannot enumerate disks:\n\n" + ex.Message, "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void FillDiskList(int selectDiskNumber)
        {
            updatingUi = true;
            lvDisks.BeginUpdate();
            try
            {
                lvDisks.Items.Clear();
                for (int i = 0; i < disks.Count; i++)
                {
                    DiskInfo d = disks[i];
                    string model = d.ModelText;
                    if (d.IsProtected) model += "  [SYSTEM - PROTECTED]";
                    string type = d.TypeText;
                    if (d.IsReadOnly) type += " / read-only";
                    if (d.IsOffline) type += " / offline";
                    ListViewItem item = new ListViewItem(new string[] {
                        "Disk " + d.Number.ToString(CultureInfo.InvariantCulture),
                        model,
                        Util.FormatBytes((double)d.SizeBytes),
                        type,
                        d.VolumesText
                    });
                    item.Tag = d;
                    item.ToolTipText = "Disk " + d.Number + ": " + d.ModelText + "\r\n" +
                        "Size: " + Util.FormatBytes((double)d.SizeBytes) + "\r\n" +
                        "Bus: " + d.TypeText + "\r\n" +
                        "Partitions: " + d.AllPartitionsText;
                    bool selectable = d.IsWritable && (d.IsUsb || allowInternal);
                    if (!selectable)
                    {
                        item.ForeColor = d.IsProtected ? Color.Firebrick : SystemColors.GrayText;
                    }
                    lvDisks.Items.Add(item);
                    if (selectable && d.Number == selectDiskNumber) item.Selected = true;
                }
            }
            finally
            {
                lvDisks.EndUpdate();
                updatingUi = false;
            }
            UpdatePlan();
        }

        private int GetSelectedDiskNumber()
        {
            DiskInfo d = GetSelectedDisk();
            return d == null ? -1 : d.Number;
        }

        private DiskInfo GetSelectedDisk()
        {
            if (lvDisks.SelectedItems.Count == 0) return null;
            return lvDisks.SelectedItems[0].Tag as DiskInfo;
        }

        private void ClearSelection()
        {
            updatingUi = true;
            try
            {
                for (int i = 0; i < lvDisks.SelectedItems.Count; i++) lvDisks.SelectedItems[i].Selected = false;
            }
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
                lblStatus.Text = "Disk " + d.Number + " is the system/boot disk and can never be selected.";
                UpdatePlan();
                return;
            }
            if (!d.IsWritable)
            {
                ClearSelection();
                lblStatus.Text = "Disk " + d.Number + " is read-only or offline and cannot be selected.";
                UpdatePlan();
                return;
            }
            if (!d.IsUsb && !allowInternal)
            {
                ClearSelection();
                lblStatus.Text = "Internal disks are disabled. Tick 'Allow internal disks' to enable Disk " + d.Number + ".";
                UpdatePlan();
                return;
            }
            lblStatus.Text = "Selected Disk " + d.Number + " (" + d.ModelText + ", " + Util.FormatBytes((double)d.SizeBytes) + ").";
            UpdatePlan();
        }

        private void OnInternalCheckedChanged()
        {
            if (updatingUi) return;
            if (chkInternal.Checked)
            {
                DialogResult r = MessageBox.Show(this,
                    "Enabling internal disks allows writing to fixed drives (SATA, NVMe, SAS, RAID, virtual disks).\r\n\r\n" +
                    "ALL partitions, files and operating systems on the selected disk will be PERMANENTLY ERASED.\r\n" +
                    "The system/boot disk is always blocked, but every other internal disk becomes selectable.\r\n\r\n" +
                    "Do you really want to enable internal disks?",
                    "WARNING: internal disks",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes)
                {
                    updatingUi = true;
                    chkInternal.Checked = false;
                    updatingUi = false;
                }
            }
            allowInternal = chkInternal.Checked;
            AppendLog(allowInternal ? "Internal disks ENABLED by user." : "Internal disks disabled.");
            int selected = GetSelectedDiskNumber();
            FillDiskList(selected);
        }

        private void OnOptionsChanged()
        {
            if (updatingUi) return;
            numMsx.Enabled = chkCustomMsx.Checked;
            UpdatePlan();
        }

        private WriteOptions BuildOptions()
        {
            WriteOptions opt = new WriteOptions();
            opt.CustomMsx = chkCustomMsx.Checked;
            opt.MsxMiB = (int)numMsx.Value;
            opt.Persistence = chkPersist.Checked;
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
                sb.AppendLine("Image  : " + EmbeddedImageSource.ImageFileName + " (ISO/EFI slice, " + Util.FormatBytes(layout.ImageBytes) + ", SHA-256 " + hash + ")");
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
                sb.AppendLine("Target : Disk " + sel.Number + " - " + sel.ModelText + " (" + Util.FormatBytes((double)sel.SizeBytes) + ", " + sel.TypeText + ")");
            }
            if (plan != null && plan.Valid && layout != null)
            {
                string isoMode = "BIOS + UEFI, copied from image";
                sb.AppendLine("ISO/EFI: " + Util.FormatMiB(plan.IsoMiB) + "  (" + isoMode + ")");
                string msxMode = "rebuilt FAT32 with ROM/CAS/DSK/UTILES/SYSBIOS/LOCALDISK/README.TXT/LEEME.TXT";
                sb.AppendLine("MSXMEDIA: " + Util.FormatMiB(plan.MsxMiB) + "  (" + (plan.RebuildMsx ? (opt.CustomMsx ? "custom size, " : "default size, ") : "") + msxMode + ")");
                if (plan.PersistSectors > 0)
                    sb.AppendLine("Persist: " + Util.FormatMiB(plan.PersistMiB) + "  (ext2 'msxpersistence', 30% of free space after MSXMEDIA, /persistence.conf -> / union)");
                else
                    sb.AppendLine("Persist: disabled");
                double unused = plan.DiskMiB - plan.TotalUsedMiB;
                if (unused < 0) unused = 0;
                sb.AppendLine("Layout : " + Util.FormatMiB(plan.TotalUsedMiB) + " used of " + Util.FormatMiB(plan.DiskMiB) + "  (" + Util.FormatMiB(unused) + " unallocated)");
            }
            if (error != null)
            {
                sb.AppendLine("Problem: " + error);
            }
            else
            {
                sb.AppendLine("Status : Ready. Click START to erase the selected disk and write the layout.");
                if (sel != null && !sel.IsUsb)
                    sb.AppendLine("WARNING: Disk " + sel.Number + " is an INTERNAL disk. All its data will be destroyed.");
            }
            lblSummary.Text = sb.ToString();
            lblSummary.ForeColor = error != null ? Color.Firebrick : SystemColors.ControlText;

            if (chkCustomMsx.Checked)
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
            btnStart.Enabled = error == null && sel != null && image != null && layout != null;
        }

        private void OnStartClicked()
        {
            if (running) return;
            DiskInfo sel = GetSelectedDisk();
            if (sel == null || image == null || layout == null) return;
            WriteOptions opt = BuildOptions();
            WritePlan plan = Planner.Compute(layout, (long)sel.SizeBytes, opt);
            if (!plan.Valid)
            {
                MessageBox.Show(this, plan.Error, "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdatePlan();
                return;
            }

            StringBuilder msg = new StringBuilder();
            msg.AppendLine("WARNING: ALL DATA ON THE SELECTED DISK WILL BE PERMANENTLY ERASED!");
            msg.AppendLine();
            msg.AppendLine("Target disk : Disk " + sel.Number + " - " + sel.ModelText);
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
            DialogResult r = MessageBox.Show(this, msg.ToString(), "Confirm destructive write",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;

            if (!sel.IsUsb)
            {
                DialogResult r2 = MessageBox.Show(this,
                    "FINAL CONFIRMATION\r\n\r\n" +
                    "Disk " + sel.Number + " is an INTERNAL disk (" + sel.ModelText + ").\r\n" +
                    "Writing " + EmbeddedImageSource.ProductName + " will effectively wipe this drive.\r\n\r\n" +
                    "Are you absolutely sure you want to continue?",
                    "Internal disk - final confirmation",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Stop, MessageBoxDefaultButton.Button2);
                if (r2 != DialogResult.Yes) return;
            }

            StartWrite(sel, opt);
        }

        private void StartWrite(DiskInfo sel, WriteOptions opt)
        {
            running = true;
            cancelRequested = false;
            msxDriveLetter = null;
            lastProgressMessage = "";
            btnOpen.Enabled = false;
            btnStart.Enabled = false;
            btnCancel.Enabled = true;
            btnRefresh.Enabled = false;
            lvDisks.Enabled = false;
            chkInternal.Enabled = false;
            chkCustomMsx.Enabled = false;
            numMsx.Enabled = false;
            chkPersist.Enabled = false;
            progress.Value = 0;
            lblStatus.Text = "Starting...";
            txtLog.Clear();
            bool allowInternalSnapshot = allowInternal;
            AppendLog("Starting write to Disk " + sel.Number + " (" + sel.ModelText + ")...");
            Thread worker = new Thread(delegate()
            {
                string letter = null;
                string error = null;
                try
                {
                    letter = PhysicalWriter.Write(image, layout, sel, opt, allowInternalSnapshot,
                        delegate(int pct, string text) { PostProgress(pct, text); },
                        delegate(string text) { PostLog(text); },
                        delegate() { return cancelRequested; });
                }
                catch (OperationCanceledException)
                {
                    error = "CANCELLED";
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                PostDone(sel, letter, error);
            });
            worker.IsBackground = true;
            worker.Name = "MSXCoreInstallWorker";
            worker.Start();
        }

        private void PostProgress(int pct, string text)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate()
                {
                    if (IsDisposed) return;
                    int v = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
                    progress.Value = v;
                    lblStatus.Text = text;
                    if (text != lastProgressMessage)
                    {
                        lastProgressMessage = text;
                        AppendLog(text);
                    }
                });
            }
            catch { }
        }

        private void PostLog(string text)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate()
                {
                    if (IsDisposed) return;
                    AppendLog(text);
                });
            }
            catch { }
        }

        private void PostDone(DiskInfo sel, string letter, string error)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate() { FinishWrite(sel, letter, error); });
            }
            catch { }
        }

        private void FinishWrite(DiskInfo sel, string letter, string error)
        {
            running = false;
            cancelRequested = false;
            btnCancel.Enabled = false;
            lvDisks.Enabled = true;
            chkInternal.Enabled = true;
            chkCustomMsx.Enabled = true;
            numMsx.Enabled = chkCustomMsx.Checked;
            chkPersist.Enabled = true;
            btnRefresh.Enabled = true;

            if (error == null)
            {
                msxDriveLetter = letter;
                progress.Value = 100;
                lblStatus.Text = "Done. MSXMEDIA is available as " + letter + ":";
                AppendLog("SUCCESS: " + EmbeddedImageSource.ProductName + " written to Disk " + sel.Number + ". MSXMEDIA assigned drive letter " + letter + ":.");
                btnOpen.Enabled = true;
                int selected = GetSelectedDiskNumber();
                try
                {
                    disks = DiskEnumerator.ListDisks();
                    FillDiskList(selected);
                }
                catch { UpdatePlan(); }
                MessageBox.Show(this,
                    EmbeddedImageSource.ProductName + " was written successfully.\r\n\r\n" +
                    "Target disk : Disk " + sel.Number + " - " + sel.ModelText + "\r\n" +
                    "MSXMEDIA    : " + letter + ":\\\r\n\r\n" +
                    "You can copy ROM/CAS/DSK files into MSXMEDIA, or boot the PC from this device (BIOS or UEFI with Secure Boot disabled).",
                    "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (error == "CANCELLED")
            {
                lblStatus.Text = "Cancelled - target disk is incomplete!";
                AppendLog("CANCELLED: write stopped by user. The target disk is INCOMPLETE and must be rewritten.");
                try { disks = DiskEnumerator.ListDisks(); FillDiskList(-1); } catch { UpdatePlan(); }
                MessageBox.Show(this,
                    "The write was cancelled.\r\n\r\nThe target disk is now INCOMPLETE and cannot be used until the write is completed again.",
                    "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                UpdatePlan();
            }
            else
            {
                lblStatus.Text = "FAILED: " + error;
                AppendLog("ERROR: " + error);
                try { disks = DiskEnumerator.ListDisks(); FillDiskList(-1); } catch { UpdatePlan(); }
                MessageBox.Show(this, "Installation failed:\r\n\r\n" + error, "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Error);
                UpdatePlan();
            }
        }

        private void OnCancelClicked()
        {
            if (!running) return;
            cancelRequested = true;
            btnCancel.Enabled = false;
            lblStatus.Text = "Cancelling - stopping after current operation...";
            AppendLog("Cancel requested by user...");
        }

        private void OnOpenClicked()
        {
            if (string.IsNullOrEmpty(msxDriveLetter))
            {
                MessageBox.Show(this, "MSXMEDIA is not available.", "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string path = msxDriveLetter + ":\\";
            if (!Directory.Exists(path))
            {
                MessageBox.Show(this, "MSXMEDIA (" + path + ") is not accessible right now. Reconnect the device or write it again.", "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Cannot open " + path + ":\r\n\r\n" + ex.Message, "MSXCore WinStaller", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
