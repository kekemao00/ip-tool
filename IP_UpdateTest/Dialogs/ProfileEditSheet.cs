using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;
using IP_UpdateTest.Core;
using IP_UpdateTest.Ui;

namespace IP_UpdateTest
{
    /// <summary>
    /// 新建或编辑配置方案：在配置方案窗口内展开的面板，保存成功后返回保存的方案。
    /// 与主界面一样用“协议”切换 IPv4 / IPv6 两页，两页的控件位置相同，切换时只换显示
    /// </summary>
    public sealed class ProfileEditSheet : SheetContent
    {
        private const float PanelWidth = 520;
        private const float LabelColumn = 84;
        private const float Step = 44;
        private const float FirstRow = 60;

        /// <summary>
        /// IPv6 页“IP 获取”的选项
        /// </summary>
        private const int Ipv6Keep = 0, Ipv6Auto = 1, Ipv6Manual = 2;

        /// <summary>
        /// IPv6 页从地址到备用 DNS 的几行（从 0 数起），不修改 IPv6 时这几行换成说明
        /// </summary>
        private const int FirstSettingRow = 3, LastSettingRow = 8;

        private readonly ThemedForm owner;
        private readonly FieldBox txtName = new FieldBox { Glyph = Glyph.Tag };
        private readonly Segmented segFamily = new Segmented();

        private readonly Segmented segIpMode = new Segmented();
        private readonly FieldBox txtIp = new FieldBox { Glyph = Glyph.Monitor, Mono = true };
        private readonly FieldBox txtMask = new FieldBox { Glyph = Glyph.Hash, Mono = true };
        private readonly FieldBox txtGateway = new FieldBox { Glyph = Glyph.Router, Mono = true };
        private readonly Segmented segDnsMode = new Segmented();
        private readonly FieldBox txtDnsMain = new FieldBox { Glyph = Glyph.Server, Mono = true };
        private readonly FieldBox txtDnsBackup = new FieldBox { Glyph = Glyph.Server, Mono = true };

        private readonly Segmented seg6Mode = new Segmented();
        private readonly FieldBox txt6Address = new FieldBox { Glyph = Glyph.Monitor, Mono = true };
        private readonly FieldBox txt6Prefix = new FieldBox { Glyph = Glyph.Hash, Mono = true };
        private readonly FieldBox txt6Gateway = new FieldBox { Glyph = Glyph.Router, Mono = true };
        private readonly Segmented seg6DnsMode = new Segmented();
        private readonly FieldBox txt6DnsMain = new FieldBox { Glyph = Glyph.Server, Mono = true };
        private readonly FieldBox txt6DnsBackup = new FieldBox { Glyph = Glyph.Server, Mono = true };

        private readonly SelectBox cbxAdapter = new SelectBox { Glyph = Glyph.Network };
        private readonly SpringButton btnSave = FooterButton("保存", ButtonKind.Primary);
        private readonly SpringButton btnCancel = FooterButton("取消", ButtonKind.Secondary);
        private readonly string[] captions = { "名称", "协议", "IP 获取", "IP 地址", "子网掩码", "默认网关", "DNS 获取", "首选 DNS", "备用 DNS", "绑定网卡" };
        private readonly string[] captions6 = { "名称", "协议", "IP 获取", "IPv6 地址", "前缀长度", "默认网关", "DNS 获取", "首选 DNS", "备用 DNS", "绑定网卡" };

        /// <summary>
        /// 编辑前的名称；新建时为 null
        /// </summary>
        private readonly string originalName;
        private readonly DateTime createTime;
        private bool confirmOverwrite;

        public ProfileEditSheet(ThemedForm owner, IpProfile profile, IEnumerable<NetworkAdapter> adapters)
        {
            this.owner = owner;
            Title = profile == null ? "新建配置方案" : "编辑配置方案";
            originalName = profile == null ? null : profile.Name;
            createTime = profile == null ? DateTime.Now : profile.CreateTime;

            segFamily.SetItems("IPv4", "IPv6");
            segIpMode.SetItems("自动获取 (DHCP)", "手动设置");
            segDnsMode.SetItems("自动获取", "手动设置");
            seg6Mode.SetItems("不修改", "自动获取", "手动设置");
            seg6DnsMode.SetItems("自动获取", "手动设置");
            txtName.Placeholder = "如：公司、家里";
            txtDnsBackup.Placeholder = "可不填";
            txt6Address.Placeholder = "如 2001:db8::10，可带 /64";
            txt6Prefix.Placeholder = "通常为 64";
            txt6Gateway.Placeholder = "如 fe80::1，可不填";
            txt6DnsMain.Placeholder = "如 2400:3200::1";
            txt6DnsBackup.Placeholder = "可不填";
            InkToolTip.Shared.SetToolTip(seg6Mode, "不修改：应用方案时网卡的 IPv6 设置保持原样");
            cbxAdapter.Format = o => ((AdapterChoice)o).Text;
            cbxAdapter.Detail = o => ((AdapterChoice)o).Mac;
            cbxAdapter.ItemGlyph = o => ((AdapterChoice)o).Mac == null ? Glyph.Minus : Glyph.Network;

            Control[] order =
            {
                txtName, segFamily,
                segIpMode, txtIp, txtMask, txtGateway, segDnsMode, txtDnsMain, txtDnsBackup,
                seg6Mode, txt6Address, txt6Prefix, txt6Gateway, seg6DnsMode, txt6DnsMain, txt6DnsBackup,
                cbxAdapter, btnSave, btnCancel
            };
            Controls.AddRange(order);
            int tab = 0;
            foreach (Control c in order) c.TabIndex = tab++;
            foreach (FieldBox field in Fields)
            {
                RegisterNative(field.Box);
                FieldBox f = field;
                f.TextChanged += (s, e) => f.SetError(null);
            }

            txtName.TextChanged += (s, e) =>
            {
                if (!confirmOverwrite) return;
                confirmOverwrite = false;
                btnSave.Text = "保存";
                PerformLayout();
            };
            // 先拆开“地址/前缀”
            txt6Address.Box.Leave += (s, e) => NormalizeIpv6Cidr();
            LoadAdapters(adapters, profile == null ? null : profile.AdapterMac);
            LoadProfile(profile);
            segFamily.SelectedIndexChanged += (s, e) => UpdateStates();
            segIpMode.SelectedIndexChanged += (s, e) => UpdateStates();
            segDnsMode.SelectedIndexChanged += (s, e) => UpdateStates();
            seg6Mode.SelectedIndexChanged += (s, e) => Ipv6Mode_Changed();
            seg6DnsMode.SelectedIndexChanged += (s, e) => UpdateStates();
            UpdateStates();

            btnSave.Click += (s, e) => Save();
            btnCancel.Click += (s, e) => Cancel();
            Accept = btnSave;
        }

        private IEnumerable<FieldBox> Fields
        {
            get
            {
                return new[] { txtName, txtIp, txtMask, txtGateway, txtDnsMain, txtDnsBackup }.Concat(Ipv6Fields);
            }
        }

        private FieldBox[] Ipv6Fields
        {
            get { return new[] { txt6Address, txt6Prefix, txt6Gateway, txt6DnsMain, txt6DnsBackup }; }
        }

        public override Control InitialFocus
        {
            get { return txtName; }
        }

        public override Size LogicalSize
        {
            get { return new Size((int)PanelWidth, (int)(FirstRow + captions.Length * Step + 22 + 20 + Metrics.PanelButtonHeight + 20)); }
        }

        private void LoadAdapters(IEnumerable<NetworkAdapter> adapters, string boundMac)
        {
            var choices = new List<AdapterChoice> { new AdapterChoice(null, "不绑定") };
            foreach (NetworkAdapter adapter in adapters.Where(a => a.MacAddressText.Length > 0))
                choices.Add(new AdapterChoice(adapter.MacAddressText, adapter.Name));

            // 绑定的网卡不在列表中（如已拔出）时也保留，避免保存时丢掉绑定
            if (!string.IsNullOrEmpty(boundMac) && !choices.Any(c => c.Mac == boundMac))
                choices.Add(new AdapterChoice(boundMac, "未连接的网卡"));

            int index = Math.Max(0, choices.FindIndex(c => c.Mac == boundMac));
            cbxAdapter.SetItems(choices.Cast<object>(), index);
        }

        private void LoadProfile(IpProfile profile)
        {
            segFamily.SelectedIndex = 0;
            if (profile == null)
            {
                segIpMode.SelectedIndex = 0;
                segDnsMode.SelectedIndex = 0;
                seg6Mode.SelectedIndex = Ipv6Keep;
                seg6DnsMode.SelectedIndex = 0;
                return;
            }

            txtName.Text = profile.Name;
            IpConfigRequest request = profile.ToRequest();
            segIpMode.SelectedIndex = request.UseDhcp ? 0 : 1;
            txtIp.Text = profile.IpAddress;
            txtMask.Text = profile.SubnetMask;
            txtGateway.Text = profile.Gateway;
            segDnsMode.SelectedIndex = request.UseDhcp && request.UseDhcpDns ? 0 : 1;
            txtDnsMain.Text = request.DnsServers.Length > 0 ? request.DnsServers[0] : "";
            txtDnsBackup.Text = request.DnsServers.Length > 1 ? request.DnsServers[1] : "";

            Ipv6ConfigRequest request6 = profile.ToIpv6Request();
            seg6Mode.SelectedIndex = request6 == null ? Ipv6Keep : request6.UseAuto ? Ipv6Auto : Ipv6Manual;
            seg6DnsMode.SelectedIndex = request6 == null || request6.UseAutoDns ? 0 : 1;
            if (request6 == null) return;
            txt6Address.Text = request6.Address;
            txt6Prefix.Text = request6.PrefixLength;
            txt6Gateway.Text = request6.Gateway;
            txt6DnsMain.Text = request6.DnsServers.Length > 0 ? request6.DnsServers[0] : "";
            txt6DnsBackup.Text = request6.DnsServers.Length > 1 ? request6.DnsServers[1] : "";
        }

        private bool IsIpv6Page
        {
            get { return segFamily.SelectedIndex == 1; }
        }

        private bool IsStatic
        {
            get { return segIpMode.SelectedIndex == 1; }
        }

        private bool IsManualDns
        {
            get { return segDnsMode.SelectedIndex == 1; }
        }

        private bool KeepsIpv6
        {
            get { return seg6Mode.SelectedIndex == Ipv6Keep; }
        }

        private bool IsManualIpv6
        {
            get { return seg6Mode.SelectedIndex == Ipv6Manual; }
        }

        private bool IsManualIpv6Dns
        {
            get { return seg6DnsMode.SelectedIndex == 1; }
        }

        /// <summary>
        /// IPv6 页选了“不修改”：设置行换成说明
        /// </summary>
        private bool ShowsKeepNote
        {
            get { return IsIpv6Page && KeepsIpv6; }
        }

        private void Ipv6Mode_Changed()
        {
            // 路由器分配的网段几乎都是 /64
            if (IsManualIpv6 && txt6Prefix.Text.Trim().Length == 0) txt6Prefix.Text = Ipv6Validator.DefaultPrefixLength.ToString();
            foreach (FieldBox box in Ipv6Fields) box.SetError(null, false);
            UpdateStates();
            if (IsManualIpv6) txt6Address.FocusInput();
        }

        private void UpdateStates()
        {
            bool isStatic = IsStatic;
            if (isStatic && !IsManualDns) segDnsMode.SelectedIndex = 1; // 静态 IP 时 DNS 只能手动设置
            segDnsMode.SetItemEnabled(0, !isStatic);
            txtIp.Enabled = txtMask.Enabled = txtGateway.Enabled = isStatic;
            txtDnsMain.Enabled = txtDnsBackup.Enabled = IsManualDns;

            bool manual6 = IsManualIpv6;
            txt6Address.Enabled = txt6Prefix.Enabled = txt6Gateway.Enabled = manual6;
            txt6DnsMain.Enabled = txt6DnsBackup.Enabled = IsManualIpv6Dns;

            bool v6 = IsIpv6Page, settings6 = v6 && !KeepsIpv6;
            foreach (Control c in new Control[] { segIpMode, txtIp, txtMask, txtGateway, segDnsMode, txtDnsMain, txtDnsBackup })
                c.Visible = !v6;
            seg6Mode.Visible = v6;
            foreach (Control c in new Control[] { txt6Address, txt6Prefix, txt6Gateway, seg6DnsMode, txt6DnsMain, txt6DnsBackup })
                c.Visible = settings6;
            Invalidate();
        }

        /// <summary>
        /// 把“2001:db8::10/64”拆成地址和前缀长度；只填了地址时前缀长度先给 64
        /// </summary>
        private void NormalizeIpv6Cidr()
        {
            if (!txt6Address.Enabled) return;
            IPAddress address;
            int prefix;
            if (Ipv6Validator.TryParseCidr(txt6Address.Text, out address, out prefix))
            {
                txt6Address.Text = address.ToString();
                txt6Prefix.Text = prefix.ToString();
            }
            else if (txt6Prefix.Text.Trim().Length == 0 && Ipv6Validator.TryParse(txt6Address.Text, out address))
            {
                txt6Prefix.Text = Ipv6Validator.DefaultPrefixLength.ToString();
            }
        }

        private Ipv6ConfigRequest BuildIpv6Request()
        {
            if (KeepsIpv6) return null;
            NormalizeIpv6Cidr();
            return new Ipv6ConfigRequest
            {
                UseAuto = !IsManualIpv6,
                Address = txt6Address.Text.Trim(),
                PrefixLength = txt6Prefix.Text.Trim(),
                Gateway = txt6Gateway.Text.Trim(),
                UseAutoDns = !IsManualIpv6Dns,
                DnsServers = IsManualIpv6Dns ? Ipv6Validator.DnsList(txt6DnsMain.Text, txt6DnsBackup.Text) : new string[0]
            };
        }

        private IpProfile BuildProfile(Ipv6ConfigRequest request6)
        {
            bool isDhcp = !IsStatic;
            bool manualDns = IsManualDns;
            var adapter = cbxAdapter.SelectedItem as AdapterChoice;
            return new IpProfile
            {
                Name = txtName.Text.Trim(),
                IsDhcp = isDhcp,
                IpAddress = isDhcp ? "" : txtIp.Text.Trim(),
                SubnetMask = isDhcp ? "" : txtMask.Text.Trim(),
                Gateway = isDhcp ? "" : txtGateway.Text.Trim(),
                ManualDns = manualDns,
                DnsMain = manualDns ? txtDnsMain.Text.Trim() : "",
                DnsBackup = manualDns ? txtDnsBackup.Text.Trim() : "",
                AdapterMac = adapter == null ? null : adapter.Mac,
                Ipv6 = Ipv6ProfileSettings.From(request6),
                CreateTime = createTime
            };
        }

        private void Save()
        {
            foreach (FieldBox field in Fields) field.SetError(null, false);
            Ipv6ConfigRequest request6 = BuildIpv6Request();
            IpProfile profile = BuildProfile(request6);
            if (profile.Name.Length == 0)
            {
                txtName.SetError("请填写名称");
                txtName.FocusInput();
                return;
            }

            // 两页的错误都标出来，先切到有错的那一页（IPv4 优先）
            List<ValidationError> errors = profile.ToRequest().Validate();
            List<ValidationError> errors6 = request6 == null ? new List<ValidationError>() : request6.Validate();
            foreach (ValidationError error in errors)
            {
                FieldBox field = FieldOf(error.Field);
                if (field.ErrorText.Length == 0) field.SetError(error.Message);
            }
            foreach (ValidationError error in errors6)
            {
                FieldBox field = Ipv6FieldOf(error.Field);
                if (field.ErrorText.Length == 0) field.SetError(error.Message);
            }
            if (errors.Count > 0 || errors6.Count > 0)
            {
                segFamily.SelectedIndex = errors.Count > 0 ? 0 : 1;
                (errors.Count > 0 ? FieldOf(errors[0].Field) : Ipv6FieldOf(errors6[0].Field)).FocusInput();
                return;
            }

            // 新建时与已有方案重名：在名称框下给出提示，再点一次保存才覆盖
            if (originalName == null && ProfileManager.Find(profile.Name) != null && !confirmOverwrite)
            {
                confirmOverwrite = true;
                btnSave.Text = "覆盖同名方案";
                txtName.SetError($"已存在名为“{profile.Name}”的方案，再点一次将覆盖它");
                PerformLayout();
                return;
            }

            try
            {
                if (originalName == null) ProfileManager.Add(profile);
                else ProfileManager.Update(originalName, profile);
            }
            catch (ArgumentException ex)
            {
                txtName.SetError(ex.Message);
                return;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                btnSave.Fail("保存失败");
                owner.Notify(NoticeKind.Error, "保存失败：" + ex.Message);
                return;
            }

            Close(profile);
        }

        private FieldBox FieldOf(IpField field)
        {
            switch (field)
            {
                case IpField.IpAddress: return txtIp;
                case IpField.SubnetMask: return txtMask;
                case IpField.Gateway: return txtGateway;
                case IpField.DnsMain: return txtDnsMain;
                default: return txtDnsBackup;
            }
        }

        private FieldBox Ipv6FieldOf(IpField field)
        {
            switch (field)
            {
                case IpField.IpAddress: return txt6Address;
                case IpField.SubnetMask: return txt6Prefix;
                case IpField.Gateway: return txt6Gateway;
                case IpField.DnsMain: return txt6DnsMain;
                default: return txt6DnsBackup;
            }
        }

        protected override void LayoutContent(float s)
        {
            int x = P(24 + LabelColumn);
            int width = Width - x - P(24);
            int h = P(Metrics.InputHeight);
            // 两页的控件位置相同
            Control[] rows = { txtName, segFamily, segIpMode, txtIp, txtMask, txtGateway, segDnsMode, txtDnsMain, txtDnsBackup, cbxAdapter };
            Control[] rows6 = { null, null, seg6Mode, txt6Address, txt6Prefix, txt6Gateway, seg6DnsMode, txt6DnsMain, txt6DnsBackup, null };
            for (int i = 0; i < rows.Length; i++)
            {
                int y = P(FirstRow + i * Step);
                var visual = new Rectangle(x, y, width, h);
                foreach (Control row in new[] { rows[i], rows6[i] })
                {
                    var field = row as FieldBox;
                    var select = row as SelectBox;
                    var seg = row as Segmented;
                    if (field != null) field.Place(visual);
                    else if (select != null) select.Place(visual);
                    else if (seg != null)
                    {
                        int sh = P(Metrics.ButtonHeight);
                        seg.SetBounds(x, y + (h - sh) / 2, Math.Min(width, seg.PreferredWidth), sh);
                    }
                }
            }
            LayoutFooter(s, btnSave, btnCancel);
        }

        protected override void PaintContent(Graphics g, double opacity, double blur)
        {
            base.PaintContent(g, opacity, blur);
            float s = S;
            string[] labels = IsIpv6Page ? captions6 : captions;
            bool keepNote = ShowsKeepNote;
            for (int i = 0; i < labels.Length; i++)
            {
                if (keepNote && i >= FirstSettingRow && i <= LastSettingRow) continue;
                var row = new RectangleF(P(24), P(FirstRow + i * Step), P(LabelColumn), P(Metrics.InputHeight));
                Typo.DrawLine(g, labels[i], TextStyle.Body, Palette.Ink2, row.X, Typo.CenterBaseline(row, TextStyle.Body, s), s, opacity, blur);
            }
            if (keepNote) PaintKeepNote(g, s, opacity, blur);

            var hint = new RectangleF(P(24 + LabelColumn + 2), P(FirstRow + captions.Length * Step), Width - P(48 + LabelColumn), P(18));
            Typo.DrawLine(g, "绑定后总是应用到该网卡；不绑定则应用到当前选中的网卡", TextStyle.Small, Palette.Ink3, hint.X,
                Typo.CenterBaseline(hint, TextStyle.Small, s), s, opacity, blur);
        }

        /// <summary>
        /// 不修改 IPv6 时，在设置行的位置说明应用方案时会怎样
        /// </summary>
        private void PaintKeepNote(Graphics g, float s, double opacity, double blur)
        {
            float x = P(24 + LabelColumn + 2);
            float width = Width - x - P(24);
            float y = P(FirstRow + FirstSettingRow * Step + 6);
            float titleH = Typo.LineHeight(TextStyle.BodyMedium, s);
            Typo.DrawLine(g, "应用此方案时不改动 IPv6", TextStyle.BodyMedium, Palette.Ink, x,
                Typo.CenterBaseline(new RectangleF(x, y, width, titleH), TextStyle.BodyMedium, s), s, opacity, blur);
            y += titleH + P(2);
            float lineH = Typo.LineHeight(TextStyle.Small, s);
            const string body = "网卡现有的 IPv6 地址、网关和 DNS 保持原样。"
                + "选“自动获取”会清除手动设置的 IPv6 地址和网关，改用路由器分配的地址";
            foreach (string line in Typo.Wrap(body, TextStyle.Small, width, s))
            {
                Typo.DrawLine(g, line, TextStyle.Small, Palette.Ink3, x, Typo.CenterBaseline(new RectangleF(x, y, width, lineH), TextStyle.Small, s), s, opacity, blur);
                y += lineH;
            }
        }

        /// <summary>
        /// 切到 IPv6 页（界面截图测试用）
        /// </summary>
        internal void ShowIpv6Page()
        {
            segFamily.SelectedIndex = 1;
        }

        /// <summary>
        /// 绑定网卡下拉框的选项
        /// </summary>
        private sealed class AdapterChoice
        {
            public AdapterChoice(string mac, string text)
            {
                Mac = mac;
                Text = text;
            }

            public string Mac { get; private set; }

            public string Text { get; private set; }
        }
    }
}
