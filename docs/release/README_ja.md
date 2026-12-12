# RS2 Campaign Monitor 2.0.0

[English](README.md) | **日本語**

Steam版『ロマンシング サガ2 リベンジオブザセブン』の非公式プレイ補助ツールです。期間戦闘回数、ジャンプポイント、クエスト情報を表示します。ゲームの進行値やセーブデータを編集しません。SetupによるConsole Probeの管理は、操作の確認後に対象ファイルと有効化設定を変更します。クエスト情報の対応範囲は一部に限られます。

## ご利用前に

本体コードはMITライセンスですが、ビルド済み配布物には別の条件が適用される第三者バイナリが含まれます。利用・再頒布前に [第三者バイナリの利用条件](THIRD-PARTY-TERMS.md) を確認し、適用される条件に同意してください。同意しない場合は、該当コンポーネントを含むビルド済み配布物を利用・再頒布しないでください。[ライセンス・通知一覧](THIRD-PARTY-NOTICES.md) も参照してください。

## 動作要件

- Windows 11 25H2 x64（ビルド26200）以降、x86-64-v2対応CPU。それ以前のOSは未検証・サポート対象外です。
- Steam PC版のゲーム。
- 公式 [UE4SS 4.0.0](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) を別途導入してください。4.0.0を基本ターゲットとします。公式 [3.0.1](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v3.0.1) は副次的なサポート対象ですが、最終候補で同等の実測を行ったものではありません。派生版は対象外です。
- [.NET 11 Runtime（x64）](https://dotnet.microsoft.com/ja-jp/download/dotnet/11.0)、[Windows App Runtime 2.7（x64）](https://learn.microsoft.com/ja-jp/windows/apps/windows-app-sdk/downloads)、[Visual C++再頒布可能パッケージ（x64）](https://learn.microsoft.com/ja-jp/cpp/windows/latest-supported-vc-redist) を別途導入してください。通常利用にPowerShellや.NET SDKは不要です。

## 導入と使用方法

1. ZIP全体を書き込み可能なフォルダーに展開します。`app`、`data`、`mod`、`config.json`、`RS2Monitor.exe`、`RS2Monitor.pri` を同じ配布構造のまま保持してください。
2. UE4SSを公式手順で導入します。Console Probeの導入・更新時にはゲームを終了してください。
3. `RS2Monitor.exe` を起動します。Setupで `Game` を含むゲームのインストールルートを指定・保存し、Console Probeの **Install**（認識済み旧版の場合は **Update**）を選択します。変更先を確認して実行してください。
4. ゲームを起動しセーブをロードしてF6キーを押すと値を取得できます。自動キャプチャも利用できます。Monitorの **Change** からSetupに戻れます。

手動導入の場合、`mod/RS2ConsoleProbe` を4.0.0なら `Game/Binaries/Win64/ue4ss/Mods`、3.0.1なら `Game/Binaries/Win64/Mods` に配置し、対応する `mods.txt` の `RS2ConsoleProbe : 1` を他の項目を壊さずに設定してください。UE4SSのログ出力を有効にしてください。異なるUE4SS配置を混在させないでください。

## トラブルシューティング

UE4SSはMonitorとは独立した不安定要因になり得ます。Monitorを終了してもUE4SSはアンロードされません。4.0.0では `Game/Binaries/Win64/ue4ss/UE4SS.log`、3.0.1では `Game/Binaries/Win64/UE4SS.log` を確認します。Console Probe管理処理が中断された場合はバックアップと `pending.txt` を保持し、[リポジトリの日本語README](https://github.com/Lilychic/rs2-campaign-monitor/blob/main/README_ja.md) の復旧手順に従ってください。未知の変更や他Modを無条件に上書きしないでください。

## プロジェクト

[Galahaddruid/rs2-campaign-monitor](https://github.com/Galahaddruid/rs2-campaign-monitor) のフォークで、Lilychicが管理しています。AIによる開発支援を利用し、設計方針と試験は作者が担当しています。詳細は [リポジトリ](https://github.com/Lilychic/rs2-campaign-monitor) を参照してください。本ツールはゲーム開発元、販売元、UE4SSプロジェクトによる公式製品ではありません。Copyright (c) 2026 RS2 Campaign Monitor contributors。[LICENSE](LICENSE) および [第三者ライセンス](THIRD-PARTY-NOTICES.md) を参照してください。
