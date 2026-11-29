using System.Text.Json;

namespace LeagueFrame;

internal sealed class HealthReader : IDisposable
{
    // Certificate override applies only to this loopback-only client, never to general traffic.
    private readonly HttpClient client = new(new HttpClientHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = (request, _, _, _) => request.RequestUri?.Host == "127.0.0.1" && request.RequestUri.Port == 2999
    }) { Timeout = TimeSpan.FromSeconds(1) };
    private bool busy;
    private DateTime next;
    private int generation;
    internal float Health { get; private set; } = 1;
    internal bool Available { get; private set; }
    internal void Reset() { generation++; Health = 1; Available = false; }
    internal async void Poll()
    {
        if (busy || DateTime.UtcNow < next) return;
        busy = true;
        int current = generation;
        next = DateTime.UtcNow.AddSeconds(1);
        try
        {
            using var response = await client.GetAsync("https://127.0.0.1:2999/liveclientdata/activeplayer");
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var stats = doc.RootElement.GetProperty("championStats");
            float max = stats.GetProperty("maxHealth").GetSingle();
            if (current == generation)
            {
                Health = max > 0 ? Math.Clamp(stats.GetProperty("currentHealth").GetSingle() / max, 0, 1) : 1;
                Available = true;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or ObjectDisposedException)
        { if (current == generation) { Health = 1; Available = false; } }
        finally { busy = false; }
    }
    public void Dispose() { generation++; client.Dispose(); }
}
