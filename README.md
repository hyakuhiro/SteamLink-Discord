# SteamLink for Discord

SteamストアのゲームページURLを、Discordで共有できるリンクに自動変換するWindowsの常駐アプリです。共有リンクのプレビューには、Steamのゲーム名、紹介文、画像が表示されます。

## 使い方

1. [Releases](https://github.com/hyakuhiro/SteamLink-Discord/releases/latest) から `SteamLink-Discord-Tray.exe` をダウンロードし、普段使う場所に保存して起動します。
2. SteamストアのゲームページURLをコピーします。
3. Discordに貼り付けます。

共有リンクを開くとSteamアプリの起動を試します。ブラウザーによっては起動の確認が出ます。自動で開かない場合は、ページの「Steamアプリで開く」ボタンを押してください。

終了するには、タスクバーの通知領域にあるアイコンを右クリックし、「終了」を選びます。

## Windowsでの自動起動

初回起動時に、現在のユーザーのスタートアップフォルダーにショートカットを登録します。次回からWindowsへのサインイン時に自動で起動します。ショートカットは最初に起動した場所のEXEを参照するため、更新する場合はアプリを終了してから同じ場所のEXEを置き換えてください。

自動起動をやめるには、Windowsの「設定」→「アプリ」→「スタートアップ」で無効にするか、スタートアップフォルダーから `SteamLink-Discord-Tray.lnk` を削除します。削除後にアプリを起動しても、ショートカットは再作成されません。

## ビルド

WindowsのPowerShellで `./build.ps1` を実行します。付属の.NET Frameworkコンパイラーで `dist/SteamLink-Discord-Tray.exe` を作成します。
