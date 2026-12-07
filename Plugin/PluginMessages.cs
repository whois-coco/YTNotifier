namespace YTNotifier.Plugin;

// ─────────────────────────────────────────────────────────────────────────────
// やりとりのメッセージ定義（約束事とデータの入れ物のみ。処理ロジックは持たない）
// JSON のフィールド名は camelCase。シリアライズ／デシリアライズ側で解決する。
// ─────────────────────────────────────────────────────────────────────────────

// ── ホスト → 本体 ────────────────────────────────────────────────────────────

/// <summary>接続直後にホストが1回だけ送る。自分のやりとりの版を名乗る。</summary>
public sealed class HelloMessage
{
    public string Type            { get; set; } = PluginProtocol.MessageTypes.Hello;
    public int    ProtocolVersion { get; set; }
    public string HostVersion     { get; set; } = string.Empty;
}

/// <summary>見つかったプラグインの一覧。<c>welcome</c> 受理後にホストが1回だけ送る。</summary>
public sealed class PluginsMessage
{
    public string Type  { get; set; } = PluginProtocol.MessageTypes.Plugins;
    public List<PluginDescriptor> Items  { get; set; } = new();

    /// <summary>読み込めなかったフォルダの一覧（本体がログに残す）。</summary>
    public List<PluginScanError>  Errors { get; set; } = new();
}

/// <summary>見つかったプラグイン1件分の説明。</summary>
public sealed class PluginDescriptor
{
    /// <summary>フォルダ名。プラグインの名札</summary>
    public string Folder  { get; set; } = string.Empty;
    /// <summary>表示名</summary>
    public string Name    { get; set; } = string.Empty;
    /// <summary>版（省略時は空文字）</summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>製作者名（<c>plugin.json</c> の <c>author</c>）。省略時は空文字。</summary>
    public string Author { get; set; } = string.Empty;
    /// <summary>プラグインの種類</summary>
    public string Type    { get; set; } = PluginProtocol.PluginTypes.JavaScript;
    /// <summary>対応する仕事の名前</summary>
    public List<string> Jobs { get; set; } = new();

    /// <summary>
    /// このプラグインが本体画面へ差し込むコントリビューション（<c>plugin.json</c> の <c>contributes</c>）。
    /// <c>null</c> ＝コントリビューション無し。スキャナが最小検証済みで、内容の解釈は本体が行う。
    /// </summary>
    public PluginContributions? Contributes { get; set; }
}

/// <summary>
/// プラグインが本体画面へ差し込むコントリビューションの集合（<c>plugin.json</c> の <c>contributes</c>）。
/// v1 で運べるのはコマンド（ボタン）のみ。
/// </summary>
public sealed class PluginContributions
{
    /// <summary>宣言されたコマンド（ボタン）の一覧。宣言順を保つ。</summary>
    public List<PluginCommand> Commands { get; set; } = new();
}

/// <summary>
/// 画面のリージョンへ差し込むコマンド1件（ボタン）の宣言。
/// 押下時に <see cref="Job"/> を <c>invoke</c> し、戻りを <see cref="Result"/> の種別で本体が描画する。
/// </summary>
public sealed class PluginCommand
{
    /// <summary>プラグイン内で一意なID。実行時は本体がフォルダ名で名前空間化する。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>ボタンのラベル。プレーンテキスト・制御文字/改行不可・表示幅の上限は本体/スキャナが強制。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>押下時に <c>invoke</c> する仕事名。当該プラグインの <c>jobs</c> に含まれること。</summary>
    public string Job { get; set; } = string.Empty;

    /// <summary>差し込み先リージョンID（<see cref="PluginProtocol.Regions"/>）。未知IDは本体が無視する。</summary>
    public List<string> Regions { get; set; } = new();

    /// <summary>
    /// 表示条件（構造化フィルタ）。キー＝コンテキスト項目名、値＝許可値リスト、複数キーは AND。
    /// 空＝常に表示。式言語ではない。
    /// </summary>
    public Dictionary<string, List<string>> When { get; set; } = new();

    /// <summary>結果の見せ方（<see cref="PluginProtocol.ResultKinds"/>）。未知値は本体が <c>none</c> 扱い。</summary>
    public string Result { get; set; } = PluginProtocol.ResultKinds.None;

    /// <summary>結果の表示先（<see cref="PluginProtocol.ResultPlacements"/>）。未知値・未指定は本体が <c>inline</c> 扱い。</summary>
    public string Placement { get; set; } = PluginProtocol.ResultPlacements.Inline;
}

/// <summary>読み込みに失敗したプラグインフォルダ1件分。</summary>
public sealed class PluginScanError
{
    /// <summary>フォルダ名</summary>
    public string Folder { get; set; } = string.Empty;
    /// <summary>読み込めなかった理由</summary>
    public string Reason { get; set; } = string.Empty;
}

/// <summary>仕事の途中経過。任意・複数回可。</summary>
public sealed class ProgressMessage
{
    public string Type { get; set; } = PluginProtocol.MessageTypes.Progress;
    public int    Id   { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>仕事の結果。<c>Output</c> は仕事ごとの JSON 文字列。</summary>
public sealed class ResultMessage
{
    public string Type   { get; set; } = PluginProtocol.MessageTypes.Result;
    public int    Id     { get; set; }
    public bool   Ok     { get; set; }
    public string Output { get; set; } = string.Empty;
    public string Error  { get; set; } = string.Empty;
}

/// <summary>本体の窓口の利用。<c>Api</c> は <c>http</c> または <c>log</c>。</summary>
public sealed class CallMessage
{
    public string Type  { get; set; } = PluginProtocol.MessageTypes.Call;
    public int    Id    { get; set; }
    public string Api   { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
}

// ── 本体 → ホスト ────────────────────────────────────────────────────────────

/// <summary><c>hello</c> への応答。</summary>
public sealed class WelcomeMessage
{
    public string Type            { get; set; } = PluginProtocol.MessageTypes.Welcome;
    public int    ProtocolVersion { get; set; }
    public bool   Accepted        { get; set; }
    public string Reason          { get; set; } = string.Empty;
}

/// <summary>仕事の依頼。待ち時間の上限は本体が仕事ごとに決める。</summary>
public sealed class InvokeMessage
{
    public string Type          { get; set; } = PluginProtocol.MessageTypes.Invoke;
    public int    Id            { get; set; }
    public string Folder        { get; set; } = string.Empty;
    public string Job           { get; set; } = string.Empty;
    public string Input         { get; set; } = string.Empty;
    /// <summary>全体の待ち時間の上限（ミリ秒）</summary>
    public int    TimeoutMs     { get; set; }
    /// <summary>無音の待ち時間の上限（ミリ秒）。ホスト側では使用しない</summary>
    public int    IdleTimeoutMs { get; set; }
}

/// <summary><c>call</c> への応答。<c>log</c> 窓口の場合 <c>Output</c> は空。</summary>
public sealed class CallResultMessage
{
    public string Type   { get; set; } = PluginProtocol.MessageTypes.CallResult;
    public int    Id     { get; set; }
    public string Output { get; set; } = string.Empty;
}

/// <summary>終了指示。</summary>
public sealed class ShutdownMessage
{
    public string Type { get; set; } = PluginProtocol.MessageTypes.Shutdown;
}

// ── 窓口（call）の入出力 ─────────────────────────────────────────────────────

/// <summary><c>http</c> 窓口の入力（<c>CallMessage.Input</c> の JSON 文字列の中身）。</summary>
public sealed class HttpCallInput
{
    public string Method      { get; set; } = string.Empty;
    public string Url         { get; set; } = string.Empty;
    public string HeadersJson { get; set; } = string.Empty;
    public string BodyText    { get; set; } = string.Empty;
}

/// <summary><c>log</c> 窓口の入力（<c>CallMessage.Input</c> の JSON 文字列の中身）。</summary>
public sealed class LogCallInput
{
    public string Message { get; set; } = string.Empty;
}
