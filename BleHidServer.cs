using System;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace CrossHidKb
{
    /// <summary>
    /// BLE HID keyboard peripheral using Windows native WinRT GATT server API.
    /// No third-party dependency. Publishes service 0x1812 (HOGP) with a single
    /// boot-keyboard Report characteristic (Notify).
    /// </summary>
    internal sealed class BleHidServer
    {
        private GattServiceProvider _provider;
        private GattLocalCharacteristic _reportChar;
        private bool _built;   // 服务是否已构建（常驻，避免每次启停重建导致句柄/CCCD 变化）

        // Delegates must be kept alive for the lifetime of the registrations.
        private TypedEventHandler<GattLocalCharacteristic, object> _subHandler;
        private TypedEventHandler<GattLocalCharacteristic, GattWriteRequestedEventArgs> _writeHandler;

        public bool Connected { get; private set; }
        public bool Advertising { get; private set; }
        public Action<string> Log { get; set; }

        private static Guid SigUuid(ushort id) =>
            new Guid(id, 0x0000, 0x1000, 0x80, 0x00, 0x00, 0x80, 0x5F, 0x9B, 0x34, 0xFB);

        private static IBuffer ToBuffer(byte[] bytes)
        {
            var writer = new DataWriter();
            writer.WriteBytes(bytes);
            return writer.DetachBuffer();
        }

        private void Say(string msg) => Log?.Invoke(msg);

        /// <summary>Build the GATT service once. Returns true on success.</summary>
        public async Task<bool> BuildAsync()
        {
            // 已构建直接复用，绝不重建：重建会让手机侧的 CCCD 订阅失效，
            // 表现为“自动连上但控制无效”，还会出现两个同名设备。
            if (_built && _provider != null)
            {
                Say("BLE: 复用已构建的 HID 服务（句柄稳定）");
                return true;
            }
            try
            {
                var adapter = await BluetoothAdapter.GetDefaultAsync();
                if (adapter == null)
                {
                    Say("BLE: 没有找到蓝牙适配器");
                    return false;
                }

                bool le = adapter.IsLowEnergySupported;
                bool peripheral = adapter.IsPeripheralRoleSupported;
                Say($"BLE: 适配器 LE={le} Peripheral={peripheral}");
                if (!le)
                {
                    Say("BLE: 适配器不支持低功耗蓝牙，无法继续");
                    return false;
                }
                if (!peripheral)
                {
                    Say("BLE: 适配器不支持 Peripheral（广播）角色，无法继续");
                    return false;
                }

                var result = await GattServiceProvider.CreateAsync(SigUuid(0x1812));
                if (result.Error != BluetoothError.Success)
                {
                    Say($"BLE: 创建 HID 服务失败: {result.Error}");
                    return false;
                }
                _provider = result.ServiceProvider;

                await CreateReadOnlyChar(0x2A4A, HidKeyMap.HidInfo, "HID Information");
                await CreateReadOnlyChar(0x2A4B, HidKeyMap.ReportMap, "Report Map");

                // Protocol Mode: 0x01 = Report Protocol. Android HID host reads this;
                // without it the device is often misclassified as a game controller.
                await CreateReadWriteChar(0x2A4E, new byte[] { 0x01 }, "Protocol Mode");

                // HID Control Point: host writes 0x00 to take device out of suspend.
                // A writable characteristic needs a WriteRequested handler.
                await CreateWriteOnlyChar(0x2A4C, "HID Control Point");

                await CreateReadOnlyChar(0x2A50, HidKeyMap.PnpId, "PnP ID");

                // Report characteristic (Notify). CCCD is created automatically.
                var rparams = new GattLocalCharacteristicParameters();
                rparams.CharacteristicProperties = GattCharacteristicProperties.Notify;
                rparams.ReadProtectionLevel = GattProtectionLevel.Plain;
                rparams.WriteProtectionLevel = GattProtectionLevel.Plain;
                var rresult = await _provider.Service.CreateCharacteristicAsync(SigUuid(0x2A4D), rparams);
                if (rresult.Error != BluetoothError.Success || rresult.Characteristic == null)
                {
                   Say($"BLE: 创建 Report 特征失败: {rresult.Error}");
                    return false;
                }
                _reportChar = rresult.Characteristic;

                _subHandler = (sender, args) =>
                {
                    int count = sender.SubscribedClients.Count;
                    bool nowConnected = count > 0;
                    if (nowConnected != Connected)
                    {
                        Connected = nowConnected;
                        Say(nowConnected ? "手机已连接，可以进入控制" : "手机已断开");
                    }
                };
                _reportChar.SubscribedClientsChanged += _subHandler;

                _built = true;
                Say("BLE: HID 服务构建完成（键盘 ID1 + 触摸 ID2 + 鼠标 ID3）");
                return true;
            }
            catch (Exception ex)
            {
                Say("BLE: 构建异常: " + ex.Message);
                return false;
            }
        }

        private async Task CreateReadOnlyChar(ushort uuid, byte[] value, string name)
        {
            var p = new GattLocalCharacteristicParameters();
            p.CharacteristicProperties = GattCharacteristicProperties.Read;
            p.ReadProtectionLevel = GattProtectionLevel.Plain;
            p.StaticValue = ToBuffer(value);
            var r = await _provider.Service.CreateCharacteristicAsync(SigUuid(uuid), p);
            Say($"BLE: {name} -> {r.Error}");
        }

        private async Task CreateReadWriteChar(ushort uuid, byte[] value, string name)
        {
            var p = new GattLocalCharacteristicParameters();
            p.CharacteristicProperties = GattCharacteristicProperties.Read | GattCharacteristicProperties.WriteWithoutResponse;
            p.ReadProtectionLevel = GattProtectionLevel.Plain;
            p.WriteProtectionLevel = GattProtectionLevel.Plain;
            p.StaticValue = ToBuffer(value);
            var r = await _provider.Service.CreateCharacteristicAsync(SigUuid(uuid), p);
            if (r.Error == BluetoothError.Success && r.Characteristic != null)
                AttachWriteHandler(r.Characteristic);
            Say($"BLE: {name} -> {r.Error}");
        }

        private async Task CreateWriteOnlyChar(ushort uuid, string name)
        {
            var p = new GattLocalCharacteristicParameters();
            p.CharacteristicProperties = GattCharacteristicProperties.WriteWithoutResponse;
            p.WriteProtectionLevel = GattProtectionLevel.Plain;
            var r = await _provider.Service.CreateCharacteristicAsync(SigUuid(uuid), p);
            if (r.Error == BluetoothError.Success && r.Characteristic != null)
                AttachWriteHandler(r.Characteristic);
            Say($"BLE: {name} -> {r.Error}");
        }

        private void AttachWriteHandler(GattLocalCharacteristic ch)
        {
            _writeHandler = (sender, args) =>
            {
                var deferral = args.GetDeferral();
                var op = args.GetRequestAsync();
                op.Completed = (info, status) =>
                {
                    try { info.GetResults()?.Respond(); } catch { }
                    deferral.Complete();
                };
            };
            ch.WriteRequested += _writeHandler;
        }

        /// <summary>Start advertising so the phone can find and pair with us.</summary>
        public bool StartAdvertising()
        {
            if (_provider == null) { Say("BLE: 服务未构建，无法广播"); return false; }
            try
            {
                var adv = new GattServiceProviderAdvertisingParameters();
                adv.IsDiscoverable = true;
                adv.IsConnectable = true;
                _provider.StartAdvertising(adv);
                Advertising = true;
                Say("BLE: 广播已启动，手机搜索蓝牙列表配对");
                return true;
            }
            catch (Exception ex)
            {
                Say("BLE: 启动广播失败: " + ex.Message);
                return false;
            }
        }

        public void StopAdvertising()
        {
            if (_provider == null) return;
            try
            {
                if (Advertising) { _provider.StopAdvertising(); Advertising = false; Say("BLE: 广播已停止"); }
            }
            catch { }
        }

        /// <summary>Send one 8-byte keyboard report. Must await each notify.</summary>
        public async Task SendReportAsync(byte[] report)
        {
            if (!Connected || _reportChar == null) return;
            try
            {
                await _reportChar.NotifyValueAsync(ToBuffer(report));
            }
            catch
            {
                Connected = false;
                Say("BLE: 发送失败，手机可能已断开");
            }
        }

        /// <summary>
        /// WinRT peripheral has no API to drop a connected central. Cycling the
        /// radio off/on forces the phone to disconnect, BUT it also destroys the
        /// BLE bonding — so it is NOT called on shutdown any more. Only use it
        /// manually when the phone is stuck. Normal stop/close keeps pairing.
        /// </summary>
        public async Task ResetRadioAsync()
        {
            try
            {
                var radios = await Radio.GetRadiosAsync();
                foreach (var radio in radios)
                {
                    if (radio.Kind != RadioKind.Bluetooth || radio.State != RadioState.On) continue;
                    var off = await radio.SetStateAsync(RadioState.Off);
                    if (off != RadioAccessStatus.Allowed) continue;
                    await Task.Delay(600);
                    await radio.SetStateAsync(RadioState.On);
                    Say("BLE: 蓝牙已复位，手机连接已断开");
                    break;
                }
            }
            catch (Exception ex)
            {
                Say("BLE: 复位蓝牙失败: " + ex.Message);
            }
        }

        /// <summary>
        /// 停止服务：只停广播并清空连接状态，保留 GATT 服务实例与配对绑定。
        /// 关键：绝不销毁 provider / 特征。销毁后下次重建，手机侧旧配对(CCCD 订阅)
        /// 会指向已失效的句柄，表现为“自动连上但控制无效、出现两个同名设备”。
        /// 保留实例后下次 StartAdvertising 复用同一服务，重连即可正常控制。
        /// 程序真正退出时，OS 会自动断开连接并回收资源，无需手动 reset radio。
        /// </summary>
        public async Task ShutdownAsync()
        {
            StopAdvertising();
            Connected = false;
            // 故意不清 _provider / _reportChar / _built / 订阅处理器：保留配对与服务实例。
            await Task.CompletedTask;
        }
    }
}
