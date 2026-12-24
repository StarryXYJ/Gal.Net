# GalNet GameApp 模板

这是独立维护的跨平台游戏应用源码。共享应用与 Desktop、Android、iOS、Browser 工程位于 `src/GameApp/GalNet.GameApp/`，可直接修改页面和行为。`app-projects.json` 指定统一导出使用的平台工程。

先配置包含相同版本 GalNet 包的 NuGet 源，然后指定版本构建：

```powershell
dotnet restore src/GameApp/GalNet.GameApp/GalNet.GameApp.Desktop -p:GalNetPackageVersion=<version>
dotnet build src/GameApp/GalNet.GameApp/GalNet.GameApp.Desktop -p:GalNetPackageVersion=<version> --no-restore
```

Live2D 默认关闭。Windows x64 构建可设置 `-p:EnableLive2D=true -p:Live2DCorePath=<Cubism Core DLL 的绝对路径>`，还原和构建使用相同属性。启用后，C# 后端和 Core DLL 会进入应用输出；关闭时不会引用或打包它们。Core 使用对应的 Live2D 许可，提供 DLL 的开发者须按许可使用及分发。

标准项目契约来自 GalNet.DefaultProjectContracts 包；编辑器或 CLI 可直接引用应用工程的已构建契约；不同构建的字节差异不会单独阻止使用。模板不含游戏内容，应用默认从同级 `pak/` 加载。平台构建还需要对应 SDK、原生依赖和签名；工程存在不代表已在该平台验收。

Sample 的自定义截图条目不在此模板中，玩家界面的普通截图功能保留。

仓库内的 Android/iOS 工程使用 `src/Infrastructure/GalNet.Media.Miniaudio/native` 中维护的原生音频源码。通过导出脚本或 `dotnet new` 生成的独立项目会包含这份源码，供移动平台构建使用。
