namespace YTNotifier.Plugin;

/// <summary>
/// サードパーティが C# で実装するプラグインの受け口。
/// 名前・版・対応する仕事などのメタ情報は plugin.json を情報源とし、この型には持たせない。
/// </summary>
public interface IYTNotifierPlugin
{
    /// <summary>
    /// 仕事を1回実行する。成功時は仕事ごとの JSON 文字列、失敗・非対応時は null を返す。
    /// 例外を投げた場合はホストが失敗として扱う。
    /// </summary>
    Task<string?> InvokeAsync(string job, string inputJson, IPluginServices services, CancellationToken cancellationToken);
}

/// <summary>
/// プラグインへ本体が提供する窓口。第1弾の JavaScript 版 httpRequest / log と同じ2つ。
/// 実体は PluginHost がパイプ越しに本体へ中継する。
/// </summary>
public interface IPluginServices
{
    /// <summary>
    /// 接続先を限定した HTTP 通信。許可ホスト・スキーム・受信量・回数上限、
    /// および Gemini 宛のみのAPIキー付与はすべて本体側で強制される。
    /// </summary>
    Task<PluginHttpResponse> HttpRequestAsync(string method, string url, string headersJson, string bodyText);

    /// <summary>本体のログへ1行残す（1メッセージ500文字・仕事1回あたり20回の上限あり）。</summary>
    void Log(string message);
}

/// <summary><see cref="IPluginServices.HttpRequestAsync"/> の戻り値。</summary>
public sealed class PluginHttpResponse
{
    /// <summary>HTTP ステータスコード。許可外・上限超過・通信失敗のときは 0。</summary>
    public int    Status { get; set; }
    /// <summary>応答本文（UTF-8 テキスト）。</summary>
    public string Body   { get; set; } = string.Empty;
}

/// <summary>
/// 本体からの <c>invoke</c> に依存せず、自前のライフサイクルで動く常駐プラグイン。
/// <c>plugin.json</c> に <c>"resident": true</c> を書くと、PluginHost が起動時に
/// （制限なし実行の子プロセス内で）専用 STA スレッドを立てて <see cref="RunAsync"/> を呼ぶ。
/// 終了指示・切断で <paramref name="cancellationToken"/> が発火する。
///
/// <para><see cref="IYTNotifierPlugin"/> との同時実装も可能だが、常駐インスタンスと
/// invoke 用インスタンスは別物として扱われる。</para>
/// </summary>
public interface IResidentPlugin
{
    /// <summary>
    /// 常駐処理を開始する。自前のウィンドウ（WPF/WinForms 等。STA スレッド上で
    /// <c>Application</c>/<c>Dispatcher</c> を用意する）や監視ループを回してよい。
    /// <paramref name="cancellationToken"/> が発火したら速やかに戻ること。
    /// </summary>
    Task RunAsync(PluginContext context, IPluginServices services, CancellationToken cancellationToken);
}

/// <summary>
/// 常駐プラグインへ起動時に渡す環境情報。すべて絶対パス。
/// </summary>
public sealed class PluginContext
{
    /// <summary><c>PluginHost.exe</c>（＝本体 exe）と同一階層のフォルダ。</summary>
    public string HostDirectory { get; init; } = string.Empty;

    /// <summary>このプラグインのフォルダ（<c>Plugins\&lt;folder&gt;</c>）。</summary>
    public string PluginDirectory { get; init; } = string.Empty;

    /// <summary>
    /// 保存先 <c>Downloads\</c>（<see cref="HostDirectory"/> と同一階層）。
    /// フォルダの存在は PluginHost が保証する。
    /// </summary>
    public string DownloadsDirectory { get; init; } = string.Empty;
}
