# 0016: Windows 10を正式サポートしない

状態: Accepted  
決定日: 2026-08-02

## 背景

Windows 10は2025年10月14日にMicrosoftの通常サポートを終了した。新版vToolの初回安定版を公開する時点では、Windows 11を中心に開発・検証するほうが、限られた検証環境を現在サポート中のOSへ集中できる。

C#、WPF、.NET 10で構築したアプリがWindows 10上で動作する可能性はあるが、それだけを理由に正式サポートすると、音声取得、OBSキャプチャ、通知、更新をWindows 10でも継続検証する必要が生じる。

## 決定

1. vTool v3の正式な動作対象をWindows 11 64-bitとする。
2. Windows 10をインストール、動作保証、テスト、個別不具合修正の対象に含めない。
3. 技術的に不要なOSバージョン判定で起動を積極的に妨げることはしない。
4. Windows 10で偶然動作しても、正式対応や動作保証を意味しない。
5. Windows 10固有の問題は、Windows 11でも再現する場合に限り通常の不具合として扱う。

## 影響

- Windows 10利用者は自己責任で起動を試せる可能性がある。
- 対応環境の案内は`Windows 11 64-bit`と明記する。
- テスト環境とサポート工数をWindows 11へ集中できる。
- 将来のWindows 10対応追加は想定しない。

## 関連

- [製品要件](../product-requirements.md)
- [技術スタックと配布構成](../architecture/technology-stack.md)
- [Microsoft: Windows 10 ESU](https://support.microsoft.com/en-us/servicing/os/windows-10/2025/10/windows-10-extended-security-updates-esu-program)
