using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using BlackHole.App.Models;

namespace BlackHole.App.Services;

/// <summary>
/// Monitora VRAM global dedicada da GPU (NVML p/ NVIDIA + DXGI/PDH p/ AMD e Intel)
/// e RAM física instalada/utilizada do sistema, atualizando automaticamente a cada 20 segundos
/// e sincronizando o header de Voz com a aba Telemetria.
/// </summary>
public sealed class VramGuardService : IDisposable
{
    public const int AutoRefreshIntervalSeconds = 20;

    private readonly KoboldEngineService _engine;
    private readonly HttpClient _httpClient;
    private readonly Lock _nvmlLock = new();
    private readonly CancellationTokenSource _timerCts = new();
    private readonly Task _pollingTask;

    private bool _nvmlAttempted;
    private bool _nvmlReady;
    private int _trackedAdapterIndex;

    public GpuVramSnapshot LastSnapshot { get; private set; }

    public event Action? OnSnapshotUpdated;

    public VramGuardService(KoboldEngineService engine, HttpClient httpClient)
    {
        _engine = engine;
        _httpClient = httpClient;
        LastSnapshot = ReadSnapshot(0);
        _pollingTask = RunPeriodicRefreshAsync(_timerCts.Token);
    }

    private async Task RunPeriodicRefreshAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(AutoRefreshIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                ReadSnapshot(_trackedAdapterIndex);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public GpuVramSnapshot ReadSnapshot(int adapterIndex = 0)
    {
        _trackedAdapterIndex = Math.Max(0, adapterIndex);
        var (ramInstalledMb, ramUsedMb, ramAvailMb) = ReadSystemMemoryMb();

        // 1) Tenta NVML nativo (nvml.dll em System32) para métricas 100% exatas em GPUs NVIDIA (idêntico ao nvidia-smi)
        if (TryReadNvidiaNvml((uint)_trackedAdapterIndex, out var nvName, out var nvTotalMb, out var nvUsedMb, out var nvFreeMb))
        {
            return UpdateSnapshot(new GpuVramSnapshot(
                Available: true,
                AdapterName: nvName,
                DedicatedTotalMb: Math.Round(nvTotalMb, 0),
                BudgetMb: Math.Round(nvTotalMb, 0),
                CurrentUsageMb: Math.Round(nvUsedMb, 0),
                AvailableMb: Math.Round(nvFreeMb, 0),
                SystemRamTotalMb: ramInstalledMb,
                SystemRamUsedMb: ramUsedMb,
                SystemRamAvailableMb: ramAvailMb,
                TelemetrySource: "NVML",
                CapturedAt: DateTime.Now));
        }

        // 2) Fallback universal Windows (AMD RX 6600, Intel, etc.): DXGI (VRAM física exata) + PDH (Uso global dedicado)
        try
        {
            var factoryIid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
            var hr = CreateDXGIFactory1(ref factoryIid, out var factoryObj);
            if (hr != 0 || factoryObj is null)
            {
                return UpdateSnapshot(new GpuVramSnapshot(
                    false, "GPU DXGI indisponível", 0, 0, 0, 0,
                    ramInstalledMb, ramUsedMb, ramAvailMb, "OS", DateTime.Now, $"HRESULT 0x{hr:X8}"));
            }

            try
            {
                var factory = (IDXGIFactory1)factoryObj;
                IDXGIAdapter1? chosen = null;
                DXGI_ADAPTER_DESC1 chosenDesc = default;
                ulong bestVram = 0;

                for (uint i = 0; i < 8; i++)
                {
                    if (factory.EnumAdapters1(i, out var adapter) != 0 || adapter is null)
                    {
                        break;
                    }

                    adapter.GetDesc1(out var desc);
                    var isSoftware = (desc.Flags & 2u) != 0; // DXGI_ADAPTER_FLAG_SOFTWARE
                    if (isSoftware)
                    {
                        Marshal.ReleaseComObject(adapter);
                        continue;
                    }

                    var vram = (ulong)desc.DedicatedVideoMemory;
                    // Se o usuário escolheu índice > 0 explicitamente, respeita; caso contrário (0 = Auto),
                    // escolhe a GPU dedicada com maior VRAM (evita selecionar iGPU integrada em PCs Full AMD Ryzen + RX 6600)
                    if (_trackedAdapterIndex > 0 && i == (uint)_trackedAdapterIndex && vram > 0)
                    {
                        if (chosen is not null) Marshal.ReleaseComObject(chosen);
                        chosen = adapter;
                        chosenDesc = desc;
                        break;
                    }

                    if (vram > bestVram)
                    {
                        if (chosen is not null) Marshal.ReleaseComObject(chosen);
                        chosen = adapter;
                        chosenDesc = desc;
                        bestVram = vram;
                    }
                    else
                    {
                        Marshal.ReleaseComObject(adapter);
                    }
                }

                if (chosen is null)
                {
                    return UpdateSnapshot(new GpuVramSnapshot(
                        false, "Nenhuma GPU dedicada detectada", 0, 0, 0, 0,
                        ramInstalledMb, ramUsedMb, ramAvailMb, "OS", DateTime.Now));
                }

                try
                {
                    var totalMb = (ulong)chosenDesc.DedicatedVideoMemory / (1024.0 * 1024.0);
                    double budgetMb = totalMb;
                    double usedMb = 0;
                    var source = "DXGI";
                    string? note = null;

                    // Tenta ler uso global real do sistema via PDH (\GPU Adapter Memory(luid_...)\Dedicated Usage)
                    if (TryReadPdhDedicatedUsageMb(chosenDesc.AdapterLuid, out var pdhUsedMb))
                    {
                        usedMb = pdhUsedMb;
                        source = "DXGI+PDH";
                    }
                    else if (chosen is IDXGIAdapter3 adapter3)
                    {
                        // Fallback p/ budget DXGI caso contador PDH esteja indisponível
                        var qhr = adapter3.QueryVideoMemoryInfo(0, 0, out var info);
                        if (qhr == 0)
                        {
                            budgetMb = info.Budget / (1024.0 * 1024.0);
                            usedMb = info.CurrentUsage / (1024.0 * 1024.0);
                            note = "Contador PDH global indisponível; exibindo uso DXGI local.";
                        }
                    }

                    var availMb = Math.Max(0, totalMb - usedMb);
                    return UpdateSnapshot(new GpuVramSnapshot(
                        true,
                        chosenDesc.Description?.Trim() ?? "GPU DXGI",
                        Math.Round(totalMb, 0),
                        Math.Round(budgetMb, 0),
                        Math.Round(usedMb, 0),
                        Math.Round(availMb, 0),
                        ramInstalledMb,
                        ramUsedMb,
                        ramAvailMb,
                        source,
                        DateTime.Now,
                        note));
                }
                finally
                {
                    Marshal.ReleaseComObject(chosen);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factoryObj);
            }
        }
        catch (Exception ex)
        {
            return UpdateSnapshot(new GpuVramSnapshot(
                false, "Sensor de GPU indisponível", 0, 0, 0, 0,
                ramInstalledMb, ramUsedMb, ramAvailMb, "OS", DateTime.Now, ex.Message));
        }
    }

    public async Task<(bool HasHeadroom, bool RecommendCpuFallback, string StatusNote)> CheckHeadroomAsync(
        int estimatedModelMb,
        VoiceSettings settings,
        int gpuDeviceIndex,
        CancellationToken cancellationToken = default)
    {
        var snap = ReadSnapshot(gpuDeviceIndex);
        if (!settings.VramGuardEnabled || !snap.Available)
        {
            return (true, false, "VramGuard inativo ou GPU sem telemetria.");
        }

        var requiredMb = estimatedModelMb + settings.VramSafetyMarginMb;
        if (snap.AvailableMb >= requiredMb)
        {
            return (true, false, $"VRAM livre ({snap.AvailableMb:0} MB / {snap.DedicatedTotalMb:0} MB) suficiente para ~{estimatedModelMb} MB.");
        }

        if (settings.AllowKoboldRouterSwapOnLowVram &&
            _engine.RunState is EngineRunState.Running or EngineRunState.ExternalServer &&
            _engine.Settings.Cli.AdminMode)
        {
            var unloaded = await TryUnloadKoboldViaAdminAsync(cancellationToken);
            if (unloaded)
            {
                await Task.Delay(600, cancellationToken);
                var afterSnap = ReadSnapshot(gpuDeviceIndex);
                if (afterSnap.AvailableMb >= estimatedModelMb)
                {
                    return (true, false, $"LLM descarregada via Admin/RouterMode (SmartCache/MMAP). VRAM livre: {afterSnap.AvailableMb:0} MB.");
                }
            }
        }

        var severeShortage = snap.AvailableMb < Math.Max(300, estimatedModelMb * 0.75);
        var msg = severeShortage
            ? $"VRAM livre ({snap.AvailableMb:0} MB) muito baixa para ~{estimatedModelMb} MB (risco de Overspill p/ RAM compartilhada). Usando fallback CPU."
            : $"Atenção: VRAM livre ({snap.AvailableMb:0} MB) abaixo da margem ideal ({requiredMb} MB), prosseguindo com cautela.";

        return (!severeShortage, severeShortage, msg);
    }

    private async Task<bool> TryUnloadKoboldViaAdminAsync(CancellationToken cancellationToken)
    {
        try
        {
            var url = $"{_engine.GetBaseEndpointUrl()}/api/admin/unload_model";
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };

            if (!string.IsNullOrWhiteSpace(_engine.Settings.Cli.AdminPassword))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _engine.Settings.Cli.AdminPassword);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(4));
            using var resp = await _httpClient.SendAsync(req, cts.Token);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private bool TryReadNvidiaNvml(uint deviceIndex, out string name, out double totalMb, out double usedMb, out double freeMb)
    {
        name = string.Empty;
        totalMb = usedMb = freeMb = 0;

        lock (_nvmlLock)
        {
            try
            {
                if (!_nvmlAttempted)
                {
                    _nvmlAttempted = true;
                    _nvmlReady = nvmlInit_v2() == 0;
                }

                if (!_nvmlReady) return false;

                if (nvmlDeviceGetHandleByIndex_v2(deviceIndex, out var handle) != 0 || handle == IntPtr.Zero)
                {
                    return false;
                }

                if (nvmlDeviceGetMemoryInfo(handle, out var mem) != 0 || mem.Total == 0)
                {
                    return false;
                }

                var nameBuf = new byte[96];
                if (nvmlDeviceGetName(handle, nameBuf, (uint)nameBuf.Length) == 0)
                {
                    var nul = Array.IndexOf(nameBuf, (byte)0);
                    name = Encoding.ASCII.GetString(nameBuf, 0, nul >= 0 ? nul : nameBuf.Length).Trim();
                }

                if (string.IsNullOrWhiteSpace(name))
                {
                    name = "NVIDIA GPU";
                }

                totalMb = mem.Total / (1024.0 * 1024.0);
                usedMb = mem.Used / (1024.0 * 1024.0);
                freeMb = mem.Free / (1024.0 * 1024.0);
                return true;
            }
            catch
            {
                _nvmlReady = false;
                return false;
            }
        }
    }

    private static bool TryReadPdhDedicatedUsageMb(long adapterLuid, out double usedMb)
    {
        usedMb = 0;
        IntPtr query = IntPtr.Zero;
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0 || query == IntPtr.Zero)
            {
                return false;
            }

            var lowPart = (uint)(adapterLuid & 0xFFFFFFFF);
            var highPart = (uint)((ulong)adapterLuid >> 32);
            var path = $@"\GPU Adapter Memory(luid_0x{highPart:X8}_0x{lowPart:X8}_phys_0)\Dedicated Usage";

            if (PdhAddEnglishCounterW(query, path, IntPtr.Zero, out var counter) != 0)
            {
                return false;
            }

            if (PdhCollectQueryData(query) != 0)
            {
                return false;
            }

            const uint PdhFmtDouble = 0x00000200;
            if (PdhGetFormattedCounterValue(counter, PdhFmtDouble, out _, out var val) != 0 || val.CStatus != 0)
            {
                return false;
            }

            usedMb = val.doubleValue / (1024.0 * 1024.0);
            return usedMb >= 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (query != IntPtr.Zero)
            {
                _ = PdhCloseQuery(query);
            }
        }
    }

    private static (double InstalledTotalMb, double UsedMb, double AvailMb) ReadSystemMemoryMb()
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref status))
            {
                var osTotalMb = status.ullTotalPhys / (1024.0 * 1024.0);
                var availMb = status.ullAvailPhys / (1024.0 * 1024.0);
                var usedMb = Math.Max(0, osTotalMb - availMb);

                double installedMb = osTotalMb;
                if (GetPhysicallyInstalledSystemMemory(out var installedKb) && installedKb > 0)
                {
                    installedMb = installedKb / 1024.0;
                }

                return (Math.Round(installedMb, 0), Math.Round(usedMb, 0), Math.Round(availMb, 0));
            }
        }
        catch
        {
        }

        return (0, 0, 0);
    }

    private GpuVramSnapshot UpdateSnapshot(GpuVramSnapshot snapshot)
    {
        LastSnapshot = snapshot;
        OnSnapshotUpdated?.Invoke();
        return snapshot;
    }

    public void Dispose()
    {
        _timerCts.Cancel();
        _timerCts.Dispose();

        lock (_nvmlLock)
        {
            if (_nvmlReady)
            {
                try
                {
                    _ = nvmlShutdown();
                }
                catch
                {
                }
                _nvmlReady = false;
            }
        }
    }

    // ---- NVML Native Interop (NVIDIA Driver System32\nvml.dll) ----

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlInit_v2();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlShutdown();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetName(IntPtr device, [Out] byte[] name, uint length);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NVML_MEMORY memory);

    [StructLayout(LayoutKind.Sequential)]
    private struct NVML_MEMORY
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    // ---- PDH Native Interop (Universal Windows GPU Counters: AMD/Intel/NVIDIA) ----

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    private static extern int PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr hQuery);

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE
    {
        public uint CStatus;
        public double doubleValue;
    }

    // ---- Kernel32 / DXGI Interop ----

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object? ppFactory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_QUERY_VIDEO_MEMORY_INFO
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }

    [ComImport]
    [Guid("770aae78-f26f-4dba-a829-253c83d1b387")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        int SetPrivateData();
        int SetPrivateDataInterface();
        int GetPrivateData();
        int GetParent();
        int EnumAdapters();
        int MakeWindowAssociation();
        int GetWindowAssociation();
        int CreateSwapChain();
        int CreateSoftwareAdapter();
        [PreserveSig]
        int EnumAdapters1(uint adapter, [MarshalAs(UnmanagedType.Interface)] out IDXGIAdapter1? ppAdapter);
    }

    [ComImport]
    [Guid("29038f61-3839-4626-91fd-086879011a05")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        int SetPrivateData();
        int SetPrivateDataInterface();
        int GetPrivateData();
        int GetParent();
        int EnumOutputs();
        int GetDesc();
        int CheckInterfaceSupport();
        [PreserveSig]
        int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
    }

    [ComImport]
    [Guid("645967A4-1392-4310-A798-8053CE3E93FD")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter3
    {
        int SetPrivateData();
        int SetPrivateDataInterface();
        int GetPrivateData();
        int GetParent();
        int EnumOutputs();
        int GetDesc();
        int CheckInterfaceSupport();
        int GetDesc1();
        int GetDesc2();
        int RegisterHardwareContentProtectionTeardownStatusEvent();
        int UnregisterHardwareContentProtectionTeardownStatusEvent();
        [PreserveSig]
        int QueryVideoMemoryInfo(uint nodeIndex, int memorySegmentGroup, out DXGI_QUERY_VIDEO_MEMORY_INFO pVideoMemoryInfo);
    }
}
