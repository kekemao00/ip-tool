using System.Net.NetworkInformation;
using IP_UpdateTest.Core;
using Xunit;

namespace IP_UpdateTest.Tests
{
    public class IpProfileTests
    {
        [Fact]
        public void ToRequest_OldDhcpProfileWithDns_KeepsAutoDns()
        {
            // 旧版本保存 DHCP 方案时也会存下当时显示的 DNS，但应用时会把 DNS 恢复为自动
            var profile = new IpProfile { IsDhcp = true, DnsMain = "192.168.3.1", ManualDns = null };

            IpConfigRequest request = profile.ToRequest();

            Assert.True(request.UseDhcp);
            Assert.True(request.UseDhcpDns);
            Assert.Empty(request.DnsServers);
        }

        [Fact]
        public void ToRequest_DhcpWithManualDns()
        {
            var profile = new IpProfile { IsDhcp = true, ManualDns = true, DnsMain = "223.5.5.5", DnsBackup = "119.29.29.29" };

            IpConfigRequest request = profile.ToRequest();

            Assert.False(request.UseDhcpDns);
            Assert.Equal(new[] { "223.5.5.5", "119.29.29.29" }, request.DnsServers);
            Assert.Empty(request.Validate());
        }

        [Fact]
        public void ToRequest_Static()
        {
            var profile = new IpProfile { IpAddress = "10.0.0.5", SubnetMask = "255.255.255.0", Gateway = "10.0.0.1", DnsMain = "10.0.0.1" };

            IpConfigRequest request = profile.ToRequest();

            Assert.False(request.UseDhcp);
            Assert.Equal("10.0.0.5", request.IpAddress);
            Assert.Equal(new[] { "10.0.0.1" }, request.DnsServers);
            Assert.Empty(request.Validate());
        }

        [Fact]
        public void ToIpv6Request_WithoutIpv6_LeavesIpv6Alone()
        {
            var profile = new IpProfile { Name = "家里", IsDhcp = true };

            Assert.Null(profile.ToIpv6Request());
            Assert.Equal("DHCP", profile.Summary);
            Assert.Equal("DHCP", profile.DetailText);
        }

        [Fact]
        public void Ipv6Settings_Manual_RoundTripsAndNormalizes()
        {
            var request = new Ipv6ConfigRequest
            {
                UseAuto = false,
                Address = "2001:DB8:0:0::10",
                PrefixLength = " 64 ",
                Gateway = "FE80::1",
                UseAutoDns = false,
                DnsServers = new[] { "2400:3200::1", "2400:3200:baba::1" }
            };
            var profile = new IpProfile { Name = "公司", IpAddress = "10.0.0.5", SubnetMask = "255.255.255.0", DnsMain = "223.5.5.5", Ipv6 = Ipv6ProfileSettings.From(request) };

            Ipv6ConfigRequest back = profile.ToIpv6Request();

            Assert.False(back.UseAuto);
            Assert.Equal("2001:db8::10", back.Address);
            Assert.Equal("64", back.PrefixLength);
            Assert.Equal("fe80::1", back.Gateway);
            Assert.False(back.UseAutoDns);
            Assert.Equal(new[] { "2400:3200::1", "2400:3200:baba::1" }, back.DnsServers);
            Assert.Empty(back.Validate());
            Assert.Equal("静态 10.0.0.5 / DNS 223.5.5.5 · IPv6 2001:db8::10", profile.Summary);
            Assert.Equal("静态 10.0.0.5 / DNS 223.5.5.5\nIPv6 2001:db8::10/64 / DNS 2400:3200::1, 2400:3200:baba::1", profile.DetailText);
        }

        [Fact]
        public void Ipv6Settings_Auto_DoesNotKeepAddress()
        {
            // 界面上自动获取时输入框里还留着网卡原来的手动地址，不应存进方案
            var request = new Ipv6ConfigRequest { UseAuto = true, Address = "2001:db8::10", PrefixLength = "64", UseAutoDns = true };

            Ipv6ProfileSettings settings = Ipv6ProfileSettings.From(request);

            Assert.False(settings.Manual);
            Assert.Equal("", settings.Address);
            Assert.True(settings.IsAllAuto);
            Assert.Equal("IPv6 自动", settings.Summary);
            Assert.True(settings.ToRequest().UseAuto);
            Assert.Empty(settings.ToRequest().Validate());
        }

        [Fact]
        public void Ipv6Settings_AutoAddressWithManualDns()
        {
            var settings = new Ipv6ProfileSettings { Manual = false, ManualDns = true, DnsMain = "2400:3200::1" };

            Ipv6ConfigRequest request = settings.ToRequest();

            Assert.True(request.UseAuto);
            Assert.False(request.UseAutoDns);
            Assert.False(settings.IsAllAuto);
            Assert.Equal("IPv6 自动 / DNS 2400:3200::1", settings.Summary);
        }

        [Fact]
        public void Clone_CopiesIpv6()
        {
            var profile = new IpProfile { Name = "公司", Ipv6 = new Ipv6ProfileSettings { Manual = true, Address = "2001:db8::10", PrefixLength = "64" } };

            IpProfile copy = profile.Clone();
            copy.Ipv6.Address = "2001:db8::20";

            Assert.Equal("2001:db8::10", profile.Ipv6.Address);
        }
    }

    public class IpConfigRequestTests
    {
        [Fact]
        public void DnsList_SkipsBlanks()
        {
            Assert.Equal(new[] { "223.5.5.5" }, IpConfigRequest.DnsList(" 223.5.5.5 ", " "));
        }

        [Fact]
        public void Validate_DhcpWithManualDnsButEmpty_RequiresMainDns()
        {
            var request = new IpConfigRequest { UseDhcp = true, UseDhcpDns = false, DnsServers = new string[0] };

            Assert.Equal(IpField.DnsMain, Assert.Single(request.Validate()).Field);
        }

        [Fact]
        public void Validate_DhcpAutoDns_NoErrors()
        {
            Assert.Empty(IpConfigRequest.Dhcp().Validate());
        }
    }

    public class NetworkAdapterTests
    {
        [Theory]
        [InlineData(1000000000L, "1 Gbps")]
        [InlineData(2500000000L, "2.5 Gbps")]
        [InlineData(100000000L, "100 Mbps")]
        [InlineData(0L, "-")]
        public void FormatSpeed(long bps, string expected)
        {
            Assert.Equal(expected, NetworkAdapter.FormatSpeed(bps));
        }

        [Fact]
        public void FormatMac_UsesWindowsStyle()
        {
            Assert.Equal("00-E2-69-6E-F7-3D", NetworkAdapter.FormatMac(PhysicalAddress.Parse("00E2696EF73D")));
            Assert.Equal("", NetworkAdapter.FormatMac(null));
        }

        [Fact]
        public void DisconnectedStaticAdapter_ShowsSavedConfig()
        {
            var adapter = new NetworkAdapter
            {
                Status = AdapterStatus.Disconnected,
                IsDhcpEnabled = false,
                ConfiguredIpAddress = "10.254.254.10",
                ConfiguredSubnetMask = "255.255.255.0",
                ConfiguredGateway = "10.254.254.1",
                ConfiguredDns = new[] { "223.5.5.5", "119.29.29.29" }
            };

            Assert.Equal("10.254.254.10", adapter.IpAddress);
            Assert.Equal("255.255.255.0", adapter.SubnetMask);
            Assert.Equal("10.254.254.1", adapter.Gateway);
            Assert.Equal("119.29.29.29", adapter.DnsBackup);
            Assert.True(adapter.HasStaticDns);
        }

        [Fact]
        public void DisconnectedDhcpAdapter_HidesStaleStaticConfig()
        {
            var adapter = new NetworkAdapter { IsDhcpEnabled = true, ConfiguredIpAddress = "10.254.254.10" };

            Assert.Equal("", adapter.IpAddress);
        }

        [Fact]
        public void DisplayNameAndStatus()
        {
            var adapter = new NetworkAdapter
            {
                Name = "以太网",
                InterfaceDescription = "Realtek Gaming 2.5GbE Family Controller",
                Status = AdapterStatus.Connected,
                LinkSpeedBps = 1000000000L,
                IsPhysical = true
            };

            Assert.Equal("以太网 — Realtek Gaming 2.5GbE Family Controller", adapter.DisplayName);
            Assert.Equal("已连接 · 1 Gbps", adapter.StatusText);

            adapter.Status = AdapterStatus.Disconnected;
            adapter.IsPhysical = false;
            adapter.IsVirtual = true;
            Assert.Equal("未连接 · 虚拟网卡", adapter.StatusText);
        }
    }
}
