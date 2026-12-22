# PmmFileManager

<img src="img/PmmFileManager.png">

## インストール

[Release](https://github.com/hatoghx/PmmFileManager/releases)

## 対応環境

Windows 11 64bit(x64)

## 使い方

1.「ファイル」→「開く」から PMM を開きます。

2.左の一覧から機能を選んで編集します。

3.「ファイル」→「保存」で PMM を保存します。

## 機能

| 機能 | 内容 |
|---|---|
| ファイルパス | モデル・アクセサリ・メディアのファイルパスを一覧表示し、検索・置換します。 |
| 検証 | ファイルの有無、パスのバイト数、モデルとアクセサリの個数を確認します。 |
| 複製/移植 | モデルやアクセサリを複製します。別の PMM からモデルを移植します。 |
| モデル外部親 | モデルの外部親を編集します。VMP の読込・保存ができます。 |
| カメラ外部親 | カメラの外部親を編集します。VCP の読込・保存ができます。 |
| VMD抽出 | モデルのモーション・モーフとカメラのモーションを VMD に書き出します。 |
| リソース収集 | PMM が使うファイルを出力先フォルダへまとめます。 |
| パス再リンク | 置換元フォルダを置換先フォルダに置き換えて、PMM と EMM を保存します。 |
| 設定 | 保存時の最適化と、保存するファイル名を設定します。 |

リソース収集では、「MMD実行ファイル」に MikuMikuDance.exe を指定してください。

## ソースコード

- `PmmFileManager`：アプリケーション本体（C#、Avalonia、Native AOT）
- `MmdAssetMethods`：PMM・PMX・VMD の読み書き。[MikuMikuMethods](https://github.com/Inwerwm/MikuMikuMethods) を元にしています。

## ライセンス

[MIT License](LICENSE)

PMM仕様予想「pmm-editor」を公開したため、以降の開発はしません。

使用している第三者のソフトウェアは [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md) にあります。
