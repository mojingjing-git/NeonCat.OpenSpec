# NeonCat.OpenSpec

`NeonCat.OpenSpec` 是 NeonCat 生态的公开契约仓库（当前版本 `0.6.4`，MIT 协议），提供三套零反射、兼容 `.NET 10 NativeAOT` 的公共契约库与独立主题校验工具。

## 仓库结构

- `src/NeonCat.Contracts`：遥测样本、语义渲染场景树（含 `SemanticAlertBanner` 严重级别告警条与指标独立配色 `CustomColorHex`）、任务栏场景（含槽位自定义色）、控制面配置快照及 Web 监控快照契约。
- `src/NeonCat.ThemeSchema`：主题结构定义、17 大 GPU 着色器家族枚举、97 项显式公开参数注册表（含各参数 `ApplicableFamilies` 适用材质家族元数据）、统一多 Pass 过采样与光学预算计算契约 `KawaseSupportCalculator`（覆盖 `Procedural`/`Wallpaper`/`Live` 背景模式）、严格校验器与可选家族适用性诊断 `LintFamilyApplicability`。
- `src/NeonCat.Protocol`：`SensorProtocol.v1` 八操作契约、`LifecycleProtocol.v1` 进程生命周期交接契约、规范遥测指标常量 `SensorMetricConstants` 及源生成 JSON 上下文。
- `src/NeonCat.Cli.Validation`：独立编译的 NativeAOT 校验 CLI，支持 `schema-export`、`init`、`validate [--lint-family]`、`inspect`、`list` 与 `diff` 命令。

## 构建、测试与打包

```powershell
dotnet test NeonCat.OpenSpec.slnx -c Release
dotnet pack NeonCat.OpenSpec.slnx -c Release -o ..\.local-feed
dotnet publish src/NeonCat.Cli.Validation/NeonCat.Cli.Validation.csproj -c Release -r win-x64 -o dist/cli-validation
```
