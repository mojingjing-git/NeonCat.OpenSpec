namespace NeonCat.Protocol;

/// <summary>
/// 跨仓共享的标准传感器指标标识符常量，与 SensorHost 遥测目录保持一一对应。
/// </summary>
public static class SensorMetricConstants
{
    public const string CpuUtilizationTotal = "cpu.utilization.total";
    public const string CpuTemperaturePackage = "cpu.temperature.package";
    public const string CpuPowerPackage = "cpu.power.package";
    public const string CpuClockLhm = "cpu.clock.lhm";
    public const string CpuVoltage = "cpu.voltage";

    public const string GpuTemperatureHotspot = "gpu.temperature.hotspot";
    public const string GpuTemperatureCore = "gpu.temperature.core";
    public const string GpuTemperatureMemory = "gpu.temperature.memory";
    public const string GpuFanSpeed = "gpu.fan.speed";

    public const string MotherboardTemperaturePrimary = "motherboard.temperature.primary";
    public const string MotherboardTemperatureVrm = "motherboard.temperature.vrm";
    public const string MotherboardTemperatureChipset = "motherboard.temperature.chipset";

    public const string FanCpuRpm = "fan.cpu.rpm";
    public const string FanCaseRpm = "fan.case.rpm";
    public const string FanAioPumpRpm = "fan.aio.pump.rpm";

    public const string LiquidTemperatureCoolant = "liquid.temperature.coolant";
    public const string LiquidFlowRate = "liquid.flow.rate";

    public const string DiskTemperature = "disk.temperature";

    public const string GameFps = "game.fps";
    public const string GameFrameTimeMs = "game.frametime.ms";
    public const string GameFrameTimeP99Ms = "game.frametime.p99.ms";
}
