using System.Net.Http;

namespace AltiumMcpCli;

public enum BgTaskStatus { Running, Done, Error }

/// <summary>
/// Tracks the lifecycle of a tool call running in the background.
/// </summary>
public sealed class BackgroundTask
{
    public int Id { get; }
    public string ToolName { get; }
    public string ArgsSummary { get; }
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
    public DateTimeOffset? CompletedAt { get; private set; }
    public BgTaskStatus Status { get; private set; } = BgTaskStatus.Running;
    public bool Success { get; private set; }
    public string ResultText { get; private set; } = "";
    public CancellationTokenSource Cts { get; }

    /// <summary>Set to true once the completion notification has been printed.</summary>
    public bool Notified { get; set; }

    public TimeSpan Elapsed => (CompletedAt ?? DateTimeOffset.Now) - StartedAt;

    public BackgroundTask(int id, string toolName, string argsSummary,
        Task<(bool success, string text)> task, CancellationTokenSource cts)
    {
        Id = id;
        ToolName = toolName;
        ArgsSummary = argsSummary;
        Cts = cts;
        _ = TrackAsync(task);
    }

    private async Task TrackAsync(Task<(bool success, string text)> task)
    {
        try
        {
            var (success, text) = await task;
            Success = success;
            ResultText = text;
            Status = success ? BgTaskStatus.Done : BgTaskStatus.Error;
        }
        catch (McpException ex)
        {
            ResultText = $"MCP error ({ex.Code}): {ex.Message}";
            Status = BgTaskStatus.Error;
        }
        catch (TaskCanceledException)
        {
            ResultText = "Cancelled.";
            Status = BgTaskStatus.Error;
        }
        catch (HttpRequestException ex)
        {
            ResultText = $"Network error: {ex.Message}";
            Status = BgTaskStatus.Error;
        }
        catch (Exception ex)
        {
            ResultText = $"{ex.GetType().Name}: {ex.Message}";
            Status = BgTaskStatus.Error;
        }
        finally
        {
            CompletedAt = DateTimeOffset.Now;
        }
    }
}
