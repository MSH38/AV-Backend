using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Core.Tests;

public sealed class DemoConferenceTests
{
    [Fact]
    public async Task Demo_state_is_relational_persistent_and_resettable()
    {
        var path = Path.Combine(Path.GetTempPath(), "av-demo-" + Guid.NewGuid().ToString("N"), "state.json");
        try
        {
            var workspace = new DemoConferenceWorkspace(new StaticEventCatalogProvider(), path);
            await workspace.LoadAsync();
            var talk = workspace.Catalog.Talks.First(t => t.Presentations.Length > 0);
            Assert.Equal(workspace.Catalog.Talks.Length, workspace.Statistics.Lectures);
            Assert.Contains(workspace.Catalog.Sessions, s => s.Id == talk.SessionId);
            await workspace.AssignAsync(talk.Id, talk.Presentations[0].Id, "Samples\\acceptance.pptx");

            var restored = new DemoConferenceWorkspace(new StaticEventCatalogProvider(), path);
            await restored.LoadAsync();
            Assert.Equal("Prepared", restored.States[talk.Id].Status);
            Assert.Equal("Samples\\acceptance.pptx", restored.States[talk.Id].FileName);
            await restored.ResetAsync();
            Assert.NotEqual("Samples\\acceptance.pptx", restored.States[talk.Id].FileName);
        }
        finally
        {
            var root = Path.GetDirectoryName(path)!;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Demo_events_are_selectable_and_rebuild_the_related_catalog()
    {
        var path = Path.Combine(Path.GetTempPath(), "av-demo-events-" + Guid.NewGuid().ToString("N"), "state.json");
        try
        {
            var workspace = new DemoConferenceWorkspace(new StaticEventCatalogProvider(), path);
            await workspace.LoadAsync();
            Assert.Equal(2, workspace.AvailableEvents.Count);
            await workspace.SelectEventAsync("TEST-EVT-002");
            Assert.Equal("TEST-EVT-002", workspace.Catalog.Id);
            Assert.Contains(workspace.Activity, x => x.Message.Contains("Healthcare Technology Forum", StringComparison.Ordinal));
            Assert.All(workspace.Catalog.Talks, talk => Assert.True(workspace.States.ContainsKey(talk.Id)));
        }
        finally
        {
            var root = Path.GetDirectoryName(path)!;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
