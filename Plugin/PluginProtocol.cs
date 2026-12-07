namespace YTNotifier.Plugin;

/// <summary>
/// 本体（YTNotifier.exe）と PluginHost.exe の間でやりとりするメッセージの形と、
/// 仕事の名前・窓口の名前を1か所で定義する。処理ロジックは持たない。
/// </summary>
public static class PluginProtocol
{
    /// <summary>
    /// やりとりの版番号。やりとりの形を壊す変更を行ったときのみ上げる。
    /// 本体のバージョン（AppConstants.AppVersion）とは無関係。
    /// 3：<c>plugins</c> メッセージ（<see cref="PluginDescriptor"/>）に
    /// <see cref="PluginDescriptor.Contributes"/> が加わった。本体・PluginHost・
    /// Plugin.dll を同時に差し替えること（本体は不一致でプラグイン機構を丸ごと無効化する）。
    /// 4：<c>contributes.commands[]</c> に表示先（<c>placement</c>）が加わった。
    /// 本体・PluginHost・Plugin.dll を同時に差し替えること。
    /// </summary>
    public const int ProtocolVersion = 4;

    /// <summary>
    /// コントリビューション SPI（<c>plugin.json</c> の <c>contributes</c>／リージョン／結果種別）の版。
    /// <see cref="ProtocolVersion"/> とは別軸で、SPI だけの小改訂ではこちらだけ上げる。
    /// 正本は PluginHost プロジェクトの <c>docs/plugin-contribution-spi.md</c>。
    /// 2：<c>contributes.commands[]</c> に表示先（<c>placement</c>）が加わった。
    /// </summary>
    public const int ContributionSpiVersion = 2;

    /// <summary>1行1メッセージの区切り文字（UTF-8・改行区切り）</summary>
    public const char MessageDelimiter = '\n';

    /// <summary>全メッセージが持つ、種類を表すフィールドの名前</summary>
    public const string TypeField = "type";

    /// <summary>メッセージの種類（全メッセージが持つ <c>type</c> フィールドの値）</summary>
    public static class MessageTypes
    {
        public const string Hello      = "hello";
        public const string Welcome    = "welcome";
        public const string Plugins    = "plugins";
        public const string Invoke     = "invoke";
        public const string Result     = "result";
        public const string Progress   = "progress";
        public const string Call       = "call";
        public const string CallResult = "callResult";
        public const string Shutdown   = "shutdown";
    }

    /// <summary>本体が提供する窓口の名前（<c>call</c> の <c>api</c> フィールドの値）</summary>
    public static class Apis
    {
        public const string Http = "http";
        public const string Log  = "log";
    }

    /// <summary>仕事の名前</summary>
    public static class Jobs
    {
        public const string Summary = "summary";

        /// <summary><c>summary</c> の入力 JSON のフィールド名（動画URL）。本体が組み立て、ホストが読む。</summary>
        public const string SummaryInputVideoUrl = "videoUrl";
    }

    /// <summary>プラグインの種類（<c>plugin.json</c> の <c>type</c> フィールドの値）</summary>
    public static class PluginTypes
    {
        public const string JavaScript = "javascript";
        public const string Lua        = "lua";
        public const string DotNet     = "dotnet";
    }

    /// <summary>
    /// 本体が公開する拡張リージョンのID（<c>contributes.commands[].regions[]</c> の値）。
    /// IDは安定・SPI の一部。本体が知らないリージョン宛のコマンドは黙って無視される（前方互換）。
    /// </summary>
    public static class Regions
    {
        /// <summary>動画詳細ポップアップのアクション行。v1 で本体が実装するのはこれのみ。</summary>
        public const string VideoDetailActions = "video.detail.actions";

        /// <summary>チャンネル右クリックメニュー。SPI 文書に予約のみ。本体実装は将来。</summary>
        public const string ChannelContextMenu = "channel.context.menu";

        /// <summary>トレイのサブメニュー。SPI 文書に予約のみ。本体実装は将来。</summary>
        public const string TrayMenu = "tray.menu";

        /// <summary>リージョンカタログの版。リージョンの追加・意味変更で上げる。</summary>
        public const int RegionCatalogVersion = 1;
    }

    /// <summary>
    /// コマンドの結果の見せ方（<c>contributes.commands[].result</c> の値）。
    /// 本体が理解する閉じた集合。未知値は本体が <see cref="None"/> 扱いにする。
    /// </summary>
    public static class ResultKinds
    {
        /// <summary>時刻つきの一覧。<c>{ "items": [ { "start", "title", "body" } ] }</c>。</summary>
        public const string Segments = "segments";

        /// <summary>見出しつき本文。<c>{ "headline", "detail" }</c>。</summary>
        public const string Text = "text";

        /// <summary>描画なし（仕事が自己完結する種類）。</summary>
        public const string None = "none";
    }

    /// <summary>
    /// コマンド結果の表示先（<c>contributes.commands[].placement</c> の値）。
    /// 本体が理解する閉じた集合。未知値・未指定は本体が <see cref="Inline"/> 扱いにする（前方互換）。
    /// </summary>
    public static class ResultPlacements
    {
        /// <summary>本文下にインライン表示（既定）。</summary>
        public const string Inline = "inline";

        /// <summary>画面右のサイド領域に表示。</summary>
        public const string Side = "side";
    }

    /// <summary>
    /// コマンド発火時に本体がプラグインへ渡す標準入力（<c>invoke</c> の <c>input</c> JSON）のフィールド名。
    /// 形：<c>{ "command": "&lt;コマンドid&gt;", "context": { ... } }</c>。
    /// </summary>
    public static class ContributionInput
    {
        /// <summary>発火したコマンドのID（<see cref="PluginCommand.Id"/>）。</summary>
        public const string Command = "command";

        /// <summary>リージョンのコンテキスト（<see cref="ContributionContext"/> のフィールド群）。</summary>
        public const string Context = "context";
    }

    /// <summary>
    /// <see cref="ContributionInput.Context"/> 配下のフィールド名。
    /// どのフィールドが入るかはリージョンごとに決まる（<c>video.detail.actions</c> は全フィールド）。
    /// </summary>
    public static class ContributionContext
    {
        public const string VideoUrl     = "videoUrl";
        public const string VideoId      = "videoId";
        public const string Kind         = "kind";
        public const string ChannelId    = "channelId";
        public const string ChannelTitle = "channelTitle";
        public const string Title        = "title";
        public const string PublishedAt  = "publishedAt";
        public const string Lang         = "lang";
    }

    /// <summary>
    /// <see cref="ContributionContext.Kind"/> の取りうる文字列値。
    /// 本体が内部の VideoKind から変換する際の正。
    /// </summary>
    public static class VideoKinds
    {
        public const string Video    = "video";
        public const string Short    = "short";
        public const string Live     = "live";
        public const string Premiere = "premiere";
    }
}
