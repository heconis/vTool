# プロファイルと保存形式

状態: Accepted

版: 1.0

最終更新: 2026-08-02

## 1. 目的

vTool v3の設定、プロファイル、登録画像、初回セットアップ下書き、旧版移行状態を、アプリ更新と分離して安全に保存する。利用者が選択した元画像を変更せず、元ファイルの移動や削除後もvToolを利用できる構成とする。

## 2. 採用方針

- アプリ共通設定とプロファイルを、スキーマバージョン付きUTF-8 JSONとして保存する。
- 登録画像はvToolの管理領域へコピーし、プロファイルJSONから`AssetId`で参照する。
- JSONに元画像の絶対パスを通常保存しない。表示用の元ファイル名だけを保持できる。
- JSONは同じディレクトリ内の一時ファイルへ書き、フラッシュ後に原子的に置き換える。
- 直前に読み込み可能だったJSONを`.bak`として1世代保持する。
- v2.31のSQLiteは読み取り専用で扱い、ステージング領域で新形式へ変換する。
- インストール先には利用者データを保存しない。

関連する採用理由は[0021: JSONプロファイルと管理画像を使用する](../decisions/0021-json-profile-and-managed-assets.md)に記録する。

## 3. 保存場所

ルートは`%LocalAppData%\vTool`とする。

```text
%LocalAppData%\vTool\
  application.json
  application.json.bak
  profiles\
    {profile-id}\
      profile.json
      profile.json.bak
      assets\
        {asset-id}.png
        {asset-id}.jpg
        {asset-id}.gif
  drafts\
    first-run\
      draft.json
      draft.json.bak
      assets\
        {asset-id}.{ext}
  migration\
    legacy-v2-result.json
    backups\
  logs\
```

- IDは小文字ハイフン付きUUID文字列とする。
- JSON内の日時はUTCのISO 8601文字列とする。
- JSON内のファイル参照は管理領域からの相対参照だけを許可する。
- 相対参照を解決した絶対パスが、対応するプロファイルまたは下書きディレクトリの外へ出る場合は無効とする。
- Velopackの`packages`やインストール先の`current`へ利用者設定を置かない。

## 4. ファイルの責務

| ファイル | 責務 |
| --- | --- |
| `application.json` | 現在のプロファイル、初回完了状態、出力ウィンドウ配置、UI状態、更新結果、旧版移行状態 |
| `profile.json` | 表情、画像割り当て、音声、動き、背景、キャラクター配置、ホットキー |
| `draft.json` | 初回セットアップ途中の画像、マイク候補、画面位置。完成プロファイルとは分離 |
| `legacy-v2-result.json` | 移行元の識別情報、成功／部分成功／失敗、移行・不足項目の一覧 |
| `assets/*` | vToolが管理する画像コピー。ファイル名はAssetIdと検証済み拡張子 |

更新確認時刻や設定画面で最後に開いた分類は`application.json`へ置く。キャラクターの見え方に関係する値は`profile.json`へ置く。

## 5. アプリ共通設定

初期スキーマの例を示す。例にない一時的な実行状態は保存しない。

```json
{
  "schemaVersion": 1,
  "currentProfileId": "20b1796e-3af0-4c0e-9043-7d216de4d111",
  "setup": {
    "completed": true,
    "lastStep": "microphone",
    "settingsEntryHintShown": true
  },
  "outputWindow": {
    "left": 120.0,
    "top": 80.0,
    "width": 960.0,
    "height": 720.0,
    "maximized": false,
    "monitorDeviceName": "DISPLAY1"
  },
  "settingsWindow": {
    "lastSection": "easy",
    "lastAdvancedSection": "audio"
  },
  "update": {
    "lastCheckedAtUtc": null,
    "pendingTargetVersion": null,
    "lastResult": null
  },
  "legacyImport": {
    "decision": "notAsked",
    "sourceFingerprint": null,
    "lastResult": null
  }
}
```

### 5.1 初回セットアップ

- `completed`はプロファイルと必須画像を正常に保存した後だけ`true`にする。
- `lastStep`は`legacyImport`、`image`、`microphone`のいずれかとし、途中再開に使用する。
- 入力途中の画像やマイクは`draft.json`に置き、`application.json`へ大きなデータを重複させない。

### 5.2 ウィンドウ配置

- 出力ウィンドウ配置はアプリ共通とし、プロファイル切り替えでウィンドウ自体を移動しない。
- 起動時にモニター構成と作業領域へ照合し、見えない配置は安全な初期値へ補正する。
- キャラクターの位置と倍率はプロファイル側に置く。

### 5.3 更新状態

- 更新適用直前に`pendingTargetVersion`を保存する。
- 再起動後、実行中バージョンが対象以上なら成功、未満なら旧版継続として`lastResult`へ記録し、pendingを消す。
- 認証トークン、ダウンロードURLの一時署名、例外の全文は保存しない。

## 6. プロファイル形式

初期スキーマの例を示す。値の範囲は読み込み時にも検証する。

```json
{
  "schemaVersion": 1,
  "profileId": "20b1796e-3af0-4c0e-9043-7d216de4d111",
  "name": "メイン",
  "createdAtUtc": "2026-08-02T09:00:00Z",
  "updatedAtUtc": "2026-08-02T09:00:00Z",
  "baseExpressionId": "d44e083a-752d-4f37-9149-61b9c59a82b3",
  "activeExpressionId": "d44e083a-752d-4f37-9149-61b9c59a82b3",
  "assets": [
    {
      "assetId": "37d64cc6-d4cb-4e8f-83a4-21054dc0fa67",
      "relativePath": "assets/37d64cc6-d4cb-4e8f-83a4-21054dc0fa67.png",
      "originalFileName": "character.png",
      "mediaType": "image/png",
      "sha256": "lowercase-hex",
      "pixelWidth": 2000,
      "pixelHeight": 3000
    }
  ],
  "expressions": [
    {
      "expressionId": "d44e083a-752d-4f37-9149-61b9c59a82b3",
      "name": "通常",
      "sortOrder": 0,
      "images": {
        "normal": "37d64cc6-d4cb-4e8f-83a4-21054dc0fa67",
        "mouthSmall": null,
        "mouthStandard": null,
        "mouthLarge": null,
        "eyesClosedIdle": null,
        "eyesClosedSpeaking": null
      },
      "hotkey": {
        "modifiers": ["alt"],
        "key": "d1"
      }
    }
  ],
  "openSettingsHotkey": null,
  "audio": {
    "mode": "microphone",
    "microphone": {
      "selection": "systemDefault",
      "endpointId": null,
      "displayName": null
    },
    "loopback": {
      "selection": "systemDefault",
      "endpointId": null,
      "displayName": null
    },
    "application": {
      "identity": null,
      "displayName": null
    },
    "automaticThreshold": true,
    "thresholds": {
      "small": 0.25,
      "standard": 0.50,
      "large": 0.75
    },
    "decay": "standard"
  },
  "motion": {
    "brightnessEnabled": true,
    "brightnessStrength": "standard",
    "jumpEnabled": true,
    "jumpStrength": "standard",
    "blinkEnabled": false,
    "blinkFrequency": "standard",
    "breathingEnabled": true,
    "breathingStrength": "standard",
    "reducedMotion": false
  },
  "display": {
    "backgroundMode": "solid",
    "backgroundColor": "#00FF00FF",
    "avatar": {
      "offsetX": 0.0,
      "offsetY": 0.0,
      "scale": 1.0,
      "locked": false
    }
  }
}
```

## 7. モデル規則

### 7.1 IDと順序

- プロファイル、表情、画像は表示名や配列位置ではなくIDで参照する。
- 表情名を変更しても画像とホットキーを維持する。
- `sortOrder`は表示順だけを表し、ホットキーを並べ替えない。
- 基準表情と現在表情はIDで保持し、`通常`という表示名へ依存しない。
- 最後の表情は削除できない。削除後に基準表情がなくなる場合は、保存前に先頭表情へ変更する。

### 7.2 画像の役割

画像の役割は次の固定列挙値とする。

| JSON | 表示上の意味 | 旧版キー |
| --- | --- | --- |
| `normal` | 通常 | `oc` |
| `mouthSmall` | 小さく話したとき | `ms` |
| `mouthStandard` | 話しているとき | `oo` |
| `mouthLarge` | 大きく話したとき | `ml` |
| `eyesClosedIdle` | 目を閉じたとき | `cc` |
| `eyesClosedSpeaking` | 話している最中のまばたき | `co` |

未登録は`null`で表し、存在しないAssetIdや読み込み不能な画像は未登録と同じフォールバック規則で扱う。別表情の画像へ暗黙に参照を書き換えない。

### 7.3 音声

- 音量としきい値は`0.0～1.0`の正規化値で保存する。
- `small < standard < large`を維持し、実装で決める最小間隔を下回る入力は保存前に補正する。
- マイクとPC全体音声は、Windowsの安定したエンドポイントIDまたは`systemDefault`を保存する。数値インデックスを保存しない。
- 表示名は利用者への説明と不足時の案内用であり、再接続の識別子にしない。
- 指定アプリ音声の安定した識別方式は技術検証後に定義する。PIDは再起動で変わるため永続識別子にしない。

### 7.4 表示

- 背景色は`#RRGGBBAA`形式とする。`transparent`では保存色を維持し、単色へ戻したときに復元する。
- キャラクター位置はクライアント領域に対する正規化オフセットとし、ウィンドウのピクセル寸法に固定しない。
- 倍率は画像本来のピクセル数ではなく、初期フィット結果に対する倍率として保存する。
- 読み込み時と操作時に安全範囲へ制限し、壊れた値でキャラクターを完全に見失わないようにする。

### 7.5 ホットキー

- 修飾キーは小文字列挙値、キーは物理スキャンコードではなくWindowsの仮想キーを安定した文字列へ変換して保存する。
- 未設定は`hotkey: null`とする。
- `openSettingsHotkey`は設定ウィンドウを開くグローバルホットキーを表し、未設定は`null`とする。
- 表情切り替えと`openSettingsHotkey`を含め、同じプロファイル内の重複を保存しない。
- OS登録に失敗しても割り当て希望は保持し、利用者へ競合を案内できるようにする。

## 8. 画像登録

画像登録は次の順で行う。

1. 利用者が選択した元ファイルを読み取り専用で開く。
2. 対応形式、ファイルサイズ、画像寸法、デコード結果を検証する。
3. SHA-256を計算し、新しいAssetIdを割り当てる。
4. 対象プロファイルの`assets`内へ一時ファイルとしてコピーし、フラッシュする。
5. 一時ファイルをAssetIdの最終名へ変更する。
6. 新しいAsset参照を持つプロファイルを原子的に保存する。
7. 保存成功後に表示を切り替える。

- 元ファイルへ書き込まず、削除もしない。
- 同名ファイルでもAssetIdが異なるため上書きしない。
- 拡張子は検出した画像形式に合わせ、利用者入力の二重拡張子をそのまま使わない。
- コピーまたはデコードに失敗した場合は新しい参照を保存せず、直前の正常な画像を維持する。
- プロファイルから参照されなくなった管理画像は、プロファイル保存成功後だけ削除候補にする。異常終了直後に必要な画像を失わないよう、起動時または明示的な保守処理で孤立を再確認してから削除する。

画像のファイルサイズ、最大寸法、アニメーションGIFの扱いは、画像登録を実装するPRでデコード負荷を測定して確定する。少なくともPNG、JPEG、GIFを選択候補とし、対応外または危険な入力でアプリ全体を終了しない。

## 9. 初回セットアップ下書き

- 画像選択画面でコピーに成功した時点で`drafts/first-run`へ画像と`draft.json`を保存する。
- マイク画面から戻っても、画像とマイク候補を維持する。
- セットアップ完了時は、下書きから完成プロファイルを新しい`profiles/{id}`へ作成する。
- `profile.json`と画像の準備が完了してから、`application.json`の`currentProfileId`と`setup.completed`を更新する。
- プロファイル作成後、アプリ共通設定更新前に異常終了した場合、完成済みだが未参照のプロファイルとして検出し、下書きから再開または安全に再利用できるようにする。
- 完了確認後に下書きを削除する。下書き削除失敗はセットアップ完了を取り消さず、次回の保守処理で片付ける。

## 10. 原子的保存

JSONごとに単一の保存キューを持ち、次の手順で保存する。

1. 保存対象の不変スナップショットを作る。
2. 同じディレクトリの`{name}.tmp-{uuid}`へUTF-8 JSONを書き込む。
3. ファイルをフラッシュし、書いたJSONを再度読み込んで最低限の形式検証を行う。
4. 既存ファイルがある場合は、OSの置換機能で新ファイルを本体へ移し、旧本体を`.bak`へ置く。
5. 新規ファイルの場合は、同一ボリューム内で一時ファイルを本体名へ変更する。
6. 完了後に古い一時ファイルを後片付けする。

- UI操作が連続する場合は短いデバウンスを行い、常に最新スナップショットを保存する。
- 異なる世代の保存を並列実行しない。
- アプリ終了時は保存キューを期限付きでフラッシュする。
- 保存失敗中もメモリ上の変更と直前の正常ファイルを区別し、利用者へ再試行を提示する。

## 11. 読み込みと復旧

1. 本体JSONを読み、スキーマと必須値を検証する。
2. 本体を読めない場合は`.bak`を試す。
3. バックアップを利用できた場合は、復旧したことを設定画面へ通知する。
4. 両方を読めない場合は壊れたファイルを上書きせず、診断用コピーを残して安全な初期状態で起動する。
5. 範囲外の数値、存在しないID、不正な相対パスは個別に補正または無効化し、プロファイル全体を捨てない。

復旧に使ったバックアップを本体へ戻す処理も原子的保存を通す。新しいスキーマを古いアプリで開いた場合は書き戻さず、対応していない設定形式であることを案内する。

## 12. スキーマバージョン移行

- `schemaVersion`はアプリ共通設定とプロファイルのそれぞれに置く。
- 変更は`1→2→3`のような連続した純粋変換として実装し、途中の版を飛ばさない。
- 移行前JSONを`migration/backups`へコピーし、元のファイルを直接編集しない。
- 全変換と検証が成功した後だけ、新しいJSONを原子的に置き換える。
- 一部の値を移せない場合は安全な既定値と移行結果を記録する。
- 実行中アプリより新しいschemaVersionは読み取り専用扱いとし、自動で初期化・上書きしない。
- JSONフィールドの追加、意味変更、単位変更、列挙値変更時は、互換性を確認してschemaVersionを更新する。

## 13. 旧版v2.31からの移行

### 13.1 読み取り規則

- 検出元は`%LocalAppData%\vTool\settings.db`とする。
- SQLite接続は読み取り専用モードで開き、PRAGMAや自動修復を含めて書き込みを行わない。
- 移行前後でDBのサイズ、最終更新日時、SHA-256を比較し、変更されていないことをテストする。
- 画像はDBに保存されたパスから読み、新版の管理領域へコピーする。元画像を移動・変更しない。
- `oc`など2文字だけの既定画像識別値は利用者ファイルとして扱わず、新版の組み込み代替画像へフォールバックする。

### 13.2 主なマッピング

| 旧版 | 新版 | 備考 |
| --- | --- | --- |
| タブ1～5 | 表情5件 | 表示名は`通常`、`表情2`～`表情5`を初期候補とする |
| `tab_num` | `activeExpressionId` | 有効範囲外なら基準表情 |
| `oc/oo/cc/co/ms/ml` | 画像の6役割 | 前掲の対応表を使用 |
| `small_mouse` | `mouthSmall`の利用 | 有効かつ利用者画像を読める場合だけ割り当てる |
| `large_mouse` | `mouthLarge`の利用 | 有効かつ利用者画像を読める場合だけ割り当てる |
| `volume_threshold` | `thresholds.standard` | 0～100から0.0～1.0へ変換 |
| `small_volume_threshold` | `thresholds.small` | 同上。順序を検証 |
| `large_volume_threshold` | `thresholds.large` | 同上。順序を検証 |
| `is_decay` | `audio.decay` | 有効は保守的なプリセットへ変換 |
| `blink_num` | `blinkFrequency` | 1～2=`low`、3=`standard`、4～5=`high` |
| `breathing` | `breathingEnabled` | 真偽値を変換 |
| `breath_num` | `breathingStrength` | 1～2=`small`、3=`standard`、4～5=`large` |
| `background_color` | `backgroundColor` | 0～255 RGBAから`#RRGGBBAA`へ変換 |
| `transparent` | `backgroundMode` | true=`transparent`、false=`solid` |
| `img_*` | `display.avatar` | 旧ウィンドウ寸法との比率から正規化。変換不能なら初期配置 |
| `Alt+1`～`Alt+5` | 各表情のhotkey | 復元できた表情へ同じ割り当て |
| `sound_type`、`sound_device` | 移行しない | 数値インデックスが不安定なためマイク画面で再選択 |

`window_*`は旧版のウィンドウ構造と新版が異なるため、出力ウィンドウ配置へ直接移行しない。安全な初期サイズで開始する。

### 13.3 ステージングと確定

1. DB構造と移行可能件数を読み、利用者へ概要を表示する。
2. `migration/staging-{uuid}`へプロファイルJSONと画像コピーを作る。
3. すべてのJSON、必須画像、相対参照を検証する。
4. 通常画像を1枚以上利用できる場合は成功または部分成功として、新しいプロファイルディレクトリへ変更する。
5. `application.json`の現在プロファイルと移行結果を原子的に更新する。
6. 確定後にステージングを後片付けする。

通常画像を1枚も利用できない場合は完成プロファイルとして確定せず、画像選択画面へ進む。コピーできた任意画像だけで利用者へ完了と誤認させない。

### 13.4 移行結果

`legacy-v2-result.json`へ次を記録する。

- 移行元DBのSHA-256、サイズ、最終更新日時
- 実行日時とvTool v3のバージョン
- 成功、部分成功、失敗
- 復元した表情数と画像数
- 安全な既定値へ置き換えた設定
- 読み込めなかった画像の元ファイル名と理由
- 音声デバイスを再選択する必要があること

通常画面では件数と短い理由だけを表示し、絶対パスや例外全文は詳細表示へ分離する。

## 14. プライバシーと安全性

- 画像と設定はローカルで完結し、更新確認以外でネットワークへ送信しない。
- ログへ画像バイト列、音声内容、GitHubトークンを記録しない。
- JSONの相対パスを正規化し、管理領域外の読み書きを禁止する。
- シンボリックリンクや再解析ポイントを経由して管理領域外へ書き込まない。
- 画像デコードは入力サイズを検証し、壊れた画像でプロセス全体を終了させない。
- 旧版DBと利用者の元画像は移行・リセット・アンインストール処理で削除しない。

## 15. 受け入れ条件

1. アプリ更新または再インストール後も`%LocalAppData%\vTool`の設定を利用できる。
2. 元画像を移動・削除した後も、管理画像からキャラクターを表示できる。
3. 保存中にプロセスを終了しても、本体またはバックアップの少なくとも一方を読み込める。
4. 新しい画像のコピーまたは保存に失敗した場合、直前の画像参照を維持する。
5. 新旧schemaVersionの読み込みと移行を自動テストできる。
6. v2.31移行前後で`settings.db`の内容、サイズ、更新日時、SHA-256が変化しない。
7. 旧版画像の一部がなくても、移行可能な設定を保持して部分成功として続行できる。
8. 管理領域外を指す相対パスを拒否する。

## 関連

- [アプリケーション構成](application-architecture.md)
- [技術スタックと配布構成](technology-stack.md)
- [初回セットアップ・ユーザーフロー](../user-flows/first-run-setup.md)
- [画像フォールバック規則](../design/image-fallback-rules.md)
- [製品要件](../product-requirements.md)
