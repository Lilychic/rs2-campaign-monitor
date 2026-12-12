# Third-party notices / 第三者ライセンス

**RS2 Campaign Monitor 2.0.0 — win-x64, framework-dependent**

The project source code and Console Probe code are licensed under the MIT license in `LICENSE`. The bundled third-party components retain their respective licenses. The project's MIT license does not relicense those components. See [Third-party terms](THIRD-PARTY-TERMS.md) before using or redistributing the binary package.

本体ソースコードとConsole Probeコードには `LICENSE` のMITライセンスが適用されます。同梱する第三者コンポーネントには各権利者のライセンスが適用され、MITへの再ライセンスは行いません。バイナリ配布物の利用・再頒布前に [第三者条件](THIRD-PARTY-TERMS.md) を確認してください。

## Component inventory / コンポーネント一覧

| Origin | Version | License and notices |
|---|---|---|
| Microsoft.WindowsAppSDK.Foundation | 2.7.0 | [Windows App SDK license](licenses/Windows-App-SDK-LICENSE.txt); [common notices](licenses/Windows-App-SDK-NOTICES.txt) |
| Microsoft.WindowsAppSDK.InteractiveExperiences | 2.7.0 | [Windows App SDK license](licenses/Windows-App-SDK-LICENSE.txt); [common notices](licenses/Windows-App-SDK-NOTICES.txt) |
| Microsoft.WindowsAppSDK.WinUI | 2.7.0 | [Windows App SDK license](licenses/Windows-App-SDK-LICENSE.txt); [common notices](licenses/Windows-App-SDK-NOTICES.txt); [WinUI notices](licenses/Windows-App-SDK-WinUI-NOTICE.txt) |
| Microsoft.Web.WebView2 | 1.0.3719.77 | [License](licenses/WebView2-LICENSE.txt); [notices](licenses/WebView2-NOTICE.txt) |
| Microsoft.Windows.SDK.NET.Ref | 10.0.26100.87 | [Windows SDK terms and REDIST reference](licenses/Windows-SDK-REFERENCE.md) |
| .NET AppHost (Microsoft.NETCore.App.Host.win-x64) | 11.0.0 | [MIT license](licenses/dotnet-MIT-LICENSE.txt); [third-party notices](licenses/dotnet-THIRD-PARTY-NOTICES.txt); [Windows licensing information](https://github.com/dotnet/core/blob/main/license-information-windows.md) |

`RS2Monitor.exe` contains a generated .NET AppHost referring to `app/RS2Monitor.dll`. The shared .NET runtime and Windows App Runtime, UE4SS, and build-only tools are not bundled in this binary package. The .NET notices are the version 11.0.0 runtime-project notice set; they are included conservatively and can cover components not shipped here.

`RS2Monitor.exe` には `app/RS2Monitor.dll` を参照する生成済み.NET AppHostが含まれます。共有ランタイム、UE4SS、ビルド専用ツールは同梱していません。.NET通知文書は11.0.0のランタイムプロジェクトの通知一式を保守的に収録したもので、非同梱コンポーネントの記載を含む場合があります。

## Shipped DLLs / 同梱DLL

All listed paths are relative to `app/`.

### Microsoft.Web.WebView2/1.0.3719.77

- `Microsoft.Web.WebView2.Core.Projection.dll`
- `Microsoft.Web.WebView2.Core.dll`
- `WebView2Loader.dll`

### Microsoft.Windows.SDK.NET.Ref/10.0.26100.87

- `Microsoft.Windows.SDK.NET.dll`
- `WinRT.Runtime.dll`

### Microsoft.WindowsAppSDK.Foundation/2.7.0

- `Microsoft.Security.Authentication.OAuth.Projection.dll`
- `Microsoft.Windows.AppLifecycle.Projection.dll`
- `Microsoft.Windows.AppNotifications.Builder.Projection.dll`
- `Microsoft.Windows.AppNotifications.Projection.dll`
- `Microsoft.Windows.ApplicationModel.Background.Projection.dll`
- `Microsoft.Windows.ApplicationModel.Background.UniversalBGTask.dll`
- `Microsoft.Windows.ApplicationModel.DynamicDependency.Projection.dll`
- `Microsoft.Windows.ApplicationModel.Resources.Projection.dll`
- `Microsoft.Windows.ApplicationModel.WindowsAppRuntime.Projection.dll`
- `Microsoft.Windows.BadgeNotifications.Projection.dll`
- `Microsoft.Windows.Foundation.Projection.dll`
- `Microsoft.Windows.Management.Deployment.Projection.dll`
- `Microsoft.Windows.Media.Capture.Projection.dll`
- `Microsoft.Windows.PushNotifications.Projection.dll`
- `Microsoft.Windows.Security.AccessControl.Projection.dll`
- `Microsoft.Windows.Storage.Pickers.Projection.dll`
- `Microsoft.Windows.Storage.Projection.dll`
- `Microsoft.Windows.System.Power.Projection.dll`
- `Microsoft.Windows.System.Projection.dll`
- `Microsoft.WindowsAppRuntime.Bootstrap.Net.dll`
- `Microsoft.WindowsAppRuntime.Bootstrap.dll`

### Microsoft.WindowsAppSDK.InteractiveExperiences/2.7.0

- `Microsoft.InteractiveExperiences.Projection.dll`

### Microsoft.WindowsAppSDK.WinUI/2.7.0

- `Microsoft.WinUI.dll`

All copyright and license notices in the accompanying original texts are retained. Microsoft and other third-party names belong to their respective owners; no endorsement is implied.
