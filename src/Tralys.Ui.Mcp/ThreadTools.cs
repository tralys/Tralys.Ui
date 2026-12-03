using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Tralys.Ui.Mcp;

[McpServerToolType]
sealed class ThreadTools(McpThread thread)
{
    [McpServerTool(Name = UiToolNames.WaitFrames), Description("Waits N of the app's frames.")]
    public async Task<int> WaitFrames(
        [Description("Number of frames to wait. Defaults to 1.")] int frames = 1
    )
    {
        frames = Math.Max(1, frames);
        await thread.WaitFrames(frames);
        return frames;
    }
}
