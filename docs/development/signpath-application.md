# SignPath Foundation申請準備

最終更新: 2026-08-13

状態: Not accepted（2026-08-13）

2026年8月13日に審査結果を受領した。コード、安全性、ライセンス、ビルド方式ではなく、GitHub上の採用状況、外部記事、独立した言及など、Foundation証明書に必要な公開認知度のシグナルが現時点では不足していることが理由だった。v3.0.0は未署名で正式公開し、利用実績と外部で確認できる認知を蓄積した後に再申請を検討する。有料契約は現時点では採用しない。

## 申請対象

| 項目 | 内容 |
| --- | --- |
| Project | vTool |
| Repository | <https://github.com/heconis/vTool> |
| License | MIT License |
| Maintainer | heconis |
| Platform | Windows 11 64-bit |
| Published release | <https://github.com/heconis/vTool/releases/tag/v3.0.0-beta.7> |
| Build system | GitHub ActionsのGitHubホストWindowsランナー |
| Distribution | GitHub Releases、BOOTH |
| Privacy policy | <https://github.com/heconis/vTool/blob/main/PRIVACY.md> |
| Code signing policy | <https://github.com/heconis/vTool/blob/main/CODE_SIGNING_POLICY.md> |
| Security policy | <https://github.com/heconis/vTool/blob/main/SECURITY.md> |

## 公開要件の確認

- [x] OSI承認のMIT Licenseで、ソースとビルド手順を公開している。
- [x] 同じ構成のWindows向けバイナリを公開済みである。
- [x] 機能、対応環境、ダウンロード、アンインストール方法をREADMEへ記載している。
- [x] プライバシーポリシーと非公開の脆弱性報告窓口を公開している。
- [x] Authors、Reviewers、ApproversをCode signing policyへ記載している。
- [x] GitHub Actionsでテストし、未署名成果物をActions artifactへ保存している。
- [x] 配布物へ製品名とリリース時に指定したバージョンを埋め込む。
- [x] 既知の脆弱性がある依存関係をリリース前に検査している。
- [ ] heconisのGitHubアカウントで多要素認証が有効であることを本人が確認する。
- [x] SignPath Foundationの申請フォームを本人が送信する（2026-08-09）。

申請時のReputationには、旧vToolを2022年12月からBOOTHで公開していることと、BOOTH上の累計ダウンロード数が2,400件であることを記載した。

## 申請フォーム用の説明案

```text
vTool is a free and open-source Windows 11 desktop application for PNG-based
streaming characters. It switches character images and applies simple motion in
response to microphone input, system audio, or audio from a selected application.
It is designed to be easy to start with a single PNG image and is commonly captured
in OBS Studio through Game Capture.

The application is maintained by heconis and licensed under the MIT License. Its
source, reproducible GitHub Actions build, privacy policy, code signing policy,
security policy, release notes, unsigned installers, and SHA-256 checksums are all
public in the repository. Releases require manual maintainer review and publication.
vTool does not include telemetry or advertising. Network access is limited to
checking and downloading user-initiated updates from this repository's GitHub Releases.
```

## 将来再申請する際の確認

- GitHub Stars、Forks、外部Contributorなど、公開リポジトリ上の採用状況
- 紹介記事、動画、SNS、コミュニティでの独立した言及
- BOOTHの累計ダウンロード数と、v3公開後の継続的な利用実績
- リリースと保守の継続性

## 将来承認された場合に行うこと

1. SignPathから案内されたGitHub AppとTrusted Build Systemを設定する。
2. 発行されたOrganization ID、Project slug、Signing policy slug、Artifact configuration slugを使い、推測値を置かずに署名ジョブを追加する。
3. Artifact configurationで製品名`vTool`と、全署名対象の製品バージョン一致を検証する。
4. 署名要求はApproverがリリースごとに手動承認する。
5. Authenticode署名、タイムスタンプ、製品名、バージョンを検証した後にチェックサムを生成し、GitHub ReleasesとBOOTHへ同一ファイルを公開する。

## 公式資料

- [SignPath Foundation application](https://signpath.org/apply.html)
- [SignPath Foundation terms](https://signpath.org/terms.html)
- [GitHub trusted build system](https://docs.signpath.io/trusted-build-systems/github)
