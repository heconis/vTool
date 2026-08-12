# コード署名とSmartScreen対応

状態: Accepted  
版: 1.2
最終更新: 2026-08-13

## 1. 目的

BOOTHまたはGitHub Releasesから取得したvToolが、公開ソースから正規の手順で作られ、公開後に改変されていないことを利用者とWindowsが確認できるようにする。

## 2. SmartScreenとは

Microsoft Defender SmartScreenは、インターネットから取得したアプリを実行するときに、ファイルと発行元の信頼性を確認するWindowsの安全機能である。

主に次の情報が判定へ使われる。

- 実行ファイルに信頼された発行元のコード署名があるか。
- 同じ発行元やファイルに、安全に利用されてきた実績があるか。
- 悪意のあるファイルまたは望ましくないアプリとして報告されていないか。

署名がない新しいEXEでは、内容が安全でも`WindowsによってPCが保護されました`と表示される可能性が高い。コード署名を付けても、初回公開直後は利用実績が少ないため警告が完全になくなるとは限らないが、発行元と改変の有無を確認でき、版をまたいで発行元の信頼実績を継続できる。

## 3. 採用方針

### 3.1 正式リリース

- vToolをOSI承認のMIT Licenseによるオープンソースプロジェクトとして公開する。
- 無償のオープンソース向けコード署名を提供するSignPath Foundationへ申請する。
- 採用後は、GitHub Actionsで公開ソースから生成した成果物だけをSignPathの検証経路へ渡す。
- SignPathの署名では、Windows上の発行元が`SignPath Foundation`と表示されることを受け入れる。
- vTool本体、更新用実行ファイル、インストーラーなど、利用者が実行するWindows PEファイルを可能な範囲で同じリリース処理から署名する。
- 署名後のファイルを変更せず、そのままGitHub ReleasesとBOOTHへ公開する。
- GitHub Releasesには公開成果物のSHA-256チェックサムも掲載する。

2026年8月13日、SignPath Foundationの初回申請は、Foundation証明書に必要な公開認知度のシグナルが現時点では不足しているとして採用されなかった。v3.0.0は本節の代替方針に従い、未署名の正式版として公開する。

### 3.2 未署名版

SignPath Foundationの採用前に公開する開発版、β版、正式版は未署名になる。

- 未署名版であることをダウンロードページへ明示する。
- SmartScreenが表示された場合の確認方法を日本語で短く案内する。
- 公開したSHA-256チェックサムとダウンロードしたファイルを照合できるようにする。
- 自己署名証明書は一般利用者のWindowsから信頼されず、警告改善にならないため公開版には使用しない。

### 3.3 SignPathを利用できない場合

申請条件を満たせない、または申請が採用されない場合は、次の順で再検討する。

1. 信頼された認証局からOVコード署名証明書を取得する。
2. Microsoft Store向けMSIXを追加し、Store配布分の署名をMicrosoftへ任せる。
3. 利用者数と費用が見合うまで未署名配布を継続し、警告とチェックサムの案内を明示する。

公開配布に自己署名証明書は使用しない。SmartScreen回避だけを目的として高価なEV証明書を選ばない。

## 4. リリース時の署名処理

1. 保護されたリリースタグからGitHub Actionsを開始する。
2. 依存関係を復元し、テストとリリースビルドを行う。
3. vTool本体の署名対象をSignPathの検証・承認処理へ送り、承認者が署名を許可する。
4. 署名済みのvTool本体をVelopackでパッケージ化する。
5. 生成したインストーラーをSignPathへ送り、承認後に署名済み成果物を取得する。
6. 署名、製品名、バージョン、タイムスタンプを自動検証する。
7. 署名処理がすべて終わった後にSHA-256チェックサムを生成する。
8. 検証済みの同一成果物をGitHub ReleasesとBOOTHへ公開する。

アプリ本体をパッケージ生成後に差し替えると、Velopackの更新メタデータとパッケージの整合性を壊すため、この順序を変更しない。

秘密鍵や署名用資格情報をソースリポジトリ、ビルド成果物、ログへ保存しない。

## 5. SignPath申請までに必要な準備

- リポジトリと配布物へMIT License本文を含める。
- 公開リポジトリにソースコードと完全なビルド手順を置く。
- vToolの機能、ダウンロード方法、アンインストール方法を文書化する。
- プライバシーポリシーを用意し、更新確認以外の情報送信有無を明記する。
- リポジトリとSignPathの関係者アカウントで多要素認証を有効にする。
- コミッター、レビュー担当、署名承認者を定義する。
- `Code signing policy`を公開し、SignPath Foundationによる署名であることを明記する。
- 署名申請前に、署名対象と同じ構成の公開版を1回リリースする。

署名導入前は、GitHub Actionsから未署名のDraft Releaseを作成し、実機確認後に公開する。SignPathのOrganization ID、Project slug、Signing policy slug、Artifact configuration slugが将来発行された場合だけ署名ジョブを追加し、推測した識別子は使用しない。

## 6. 利用者への表示

- 通常のアプリ画面へコード署名やSmartScreenの説明を常時表示しない。
- ダウンロードページの`初めて起動する方へ`に、必要な場合だけ警告画面の説明を置く。
- `vToolについて`にはアプリのバージョンを表示するが、署名方式の技術詳細は表示しない。
- 署名検証に失敗した更新パッケージは適用せず、現在のバージョンを継続する。

## 7. 受け入れ条件

- 署名導入後の公開ファイルで、署名とタイムスタンプをWindows標準ツールから確認できる。
- BOOTHとGitHub Releasesに同一ハッシュのインストーラーを公開できる。
- 署名済みファイルを後から変更せずに配布する。
- 署名または更新パッケージ検証に失敗した場合、vToolを終了せず現行版を継続できる。
- 未署名版では、利用者が配布元とチェックサムを確認できる。

## 関連

- [技術スタックと配布構成](technology-stack.md)
- [オープンソースライセンス方針](licensing.md)
- [リリース手順](../development/release-process.md)
- [製品要件](../product-requirements.md)
- [0018: SignPath Foundationを第一候補としてコード署名する](../decisions/0018-code-signing-and-smartscreen.md)
- [Microsoft: SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
- [Microsoft: Code signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)
- [SignPath Foundation](https://signpath.org/)
- [SignPath FoundationのOSS条件](https://signpath.org/terms.html)
