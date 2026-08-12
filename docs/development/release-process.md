# リリース手順

状態: Implemented

版: 1.1

最終更新: 2026-08-13

## 1. 対象

Windows 11 64-bit向けの自己完結型インストーラーを正式な配布形式とする。GitHub Releasesをアプリ内更新の配布元とし、BOOTHには同じビルドで生成した`vTool-Setup.exe`を掲載する。

SignPath Foundationの無償OSSプログラムは、公開認知度に関する基準を現時点で満たさず採用されなかった。v3.0.0は未署名の正式版として公開し、SmartScreenの案内とSHA-256チェックサムを提供する。利用実績を蓄積した後に再申請を検討する。

## 2. ローカル検証

```powershell
dotnet restore vTool.sln
dotnet format vTool.sln --no-restore --verify-no-changes
dotnet test vTool.sln --configuration Release --no-restore
./eng/build-release.ps1 -Version 3.0.0-beta.1
```

成果物は`artifacts/product-release/Releases`へ生成する。

| ファイル | 用途 |
| --- | --- |
| `vTool-Setup.exe` | BOOTHとGitHubから配布するインストーラー |
| `heconis.vTool-*-full.nupkg` | Velopackの完全更新パッケージ |
| `releases.win.json`、`assets.win.json`、`RELEASES` | 更新情報 |
| `SHA256SUMS.txt` | 公開ファイルの整合性確認 |
| `*-Portable.zip` | 検証用。初期リリースでは正式配布しない |

## 3. 未署名リリースの公開

アプリは認証情報を持たずにGitHub Releasesを確認するため、`heconis/vTool`リポジトリをPublicにしておく。PrivateではGitHub APIが404を返し、更新を確認できない。アクセストークンをアプリへ埋め込まない。

1. GitHub Actionsの`Build draft release`をSemVer形式のバージョンで手動実行する。
2. 全テストに合格したことを確認する。
3. Actionsの未署名成果物を取得し、`SHA256SUMS.txt`と一致することを確認する。
4. Draft Releaseの説明へ未署名であること、Windows 11 64-bit向けであること、既知の制限を記載する。
5. インストール、起動、OBS出力、設定維持、更新をWindows 11実機で確認する。
6. 確認済みのDraft Releaseを公開する。
7. GitHub Releasesへ公開したものと同一ハッシュの`vTool-Setup.exe`をBOOTHへ掲載する。

安定版の更新確認はプレリリースを対象にしない。ベータ間の更新検証では、検証専用リリースまたはフィードを用いる。

## 4. Windows 11実機確認

- 新規インストール後にvToolが起動する。
- 初回セットアップを完了できる。
- メイン画面のダブルクリックとタスクトレイから、別ウィンドウの設定画面を開ける。
- `vToolについて`にインストールしたバージョンが表示される。
- 再起動、上書きインストール、アップデート後も設定とプロフィールを維持する。
- 更新確認に失敗しても、キャラクター表示、マイク反応、設定操作を継続する。
- 更新ダウンロードをキャンセルでき、キャンセル後に再試行できる。
- 利用者の確認なしに更新、終了、再起動しない。
- OBSゲームキャプチャで背景透過と継続描画を確認する。

Velopack 1.2.0のインストーラーは、既にインストール済みの画面で`インストール フォルダーを開く`を選ぶと、Explorerを開いた後に同じ画面へ戻る。この画面は`キャンセル`で閉じられる。vToolが複数起動している動作ではない。

## 5. 将来コード署名を導入する場合

SignPathのOrganization ID、Project slug、Signing policy slug、Artifact configuration slugは申請承認後に確定する。それまでは推測した値や空の署名処理をリリースワークフローへ置かない。

承認後は次の順序で署名経路を追加する。

1. GitHubホストランナーで公開ソースをチェックアウトし、テストする。
2. アプリ本体の署名対象をビルドし、GitHub Actionsの成果物としてアップロードする。
3. SignPathのGitHub Actionで署名要求を提出し、手動承認を待つ。
4. 署名済みアプリをVelopackでパッケージ化する。
5. 生成したインストーラーを署名し、署名とタイムスタンプを検証する。
6. 最後にSHA-256チェックサムを生成し、Draft Releaseへ登録する。

署名済みファイルをパッケージ生成後に差し替えない。更新メタデータとパッケージの整合性を維持するため、アプリ本体の署名はVelopackパッケージ生成前に行う。

## 6. 正式版公開時の文書切り替え

`v3.0.0`の成果物と公開日が確定するまで、READMEの配布状況は公開ベータのまま維持する。正式版を公開するPRまたはリリースコミットで、次を同時に切り替える。

1. READMEの配布状況を`v3.0.0`正式版へ変更し、ダウンロード導線をBOOTHとGitHub Releasesへ向ける。
2. READMEと利用ガイドのコード署名に関する説明を、実際の署名状態と発行元に合わせる。
3. [v3.0.0リリースノート](../releases/3.0.0.md)の署名状態を確定する。
4. [BOOTH掲載文](../distribution/booth-listing-v3.md)のコード署名欄を、署名済みの場合だけ追加する。
5. GitHub ReleasesとBOOTHの公開後に、[正式公開告知](../distribution/release-announcement-v3.md)の確認項目を完了して投稿する。

## 7. アンインストール

Windows 11の`設定` → `アプリ` → `インストールされているアプリ`からvToolをアンインストールする。

設定を残したくない場合は、アンインストール後に`%LocalAppData%\vTool`を削除する。設定移行元の旧版`settings.db`はvTool v3のアンインストールやデータ削除では変更しない。
