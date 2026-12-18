# NeonCat.OpenSpec

`NeonCat.OpenSpec` 是 NeonCat 生态的公开契约仓库，采用 MIT 协议发布，提供三套零反射、兼容 `.NET 10 NativeAOT` 的公共契约库与独立主题校验工具。

## 仓库结构

- `src/NeonCat.Contracts`：遥测样本、语义渲染场景树、任务栏场景、控制面配置快照及 Web 监控快照契约。
- `src/NeonCat.ThemeSchema`：主题结构定义、6 大 GPU 着色器家族枚举、60 项显式公开参数注册表、多 Pass 过采样计算公式及严格校验器。
- `src/NeonCat.Protocol`：`SensorProtocol.v1` 五操作契约、`LifecycleProtocol.v1` 进程生命周期交接契约及源生成 JSON 上下文。
- `src/NeonCat.Cli.Validation`：独立编译的 NativeAOT 校验 CLI，支持主题 JSON 校验、参数元数据导出与协议帧校验。

## 构建与打包

```powershell
dotnet build NeonCat.OpenSpec.slnx -c Release
dotnet publish src/NeonCat.Cli.Validation/NeonCat.Cli.Validation.csproj -c Release -r win-x64 -o dist/cli-validation
```
