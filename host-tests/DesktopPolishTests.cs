using System.Text.Json;
using System.Text.Json.Nodes;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public sealed class DesktopPolishTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("LuminaPolish_").FullName;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }
    [Theory]
    [InlineData("")]
    [InlineData("{broken")]
    [InlineData("[]")]
    public void InvalidPrimaryRecoversBackupWithoutDestroyingEvidence(string broken)
    {
        var path = Path.Combine(_root, "config.json");
        var store = new ConfigStore(path);
        store.SaveAtomic("{\"n\":1}"); store.SaveAtomic("{\"n\":2}");
        File.WriteAllText(path, broken);
        Assert.Equal(1, store.LoadOrNull()!["n"]!.GetValue<int>());
        Assert.Equal(broken, File.ReadAllText(Assert.Single(Directory.GetFiles(_root, "config.json.corrupt-*"))));
        Assert.Equal(1, JsonNode.Parse(File.ReadAllText(path + ".bak"))!["n"]!.GetValue<int>());
        store.SaveAtomic("{\"n\":3}");
        Assert.Equal(3, store.LoadOrNull()!["n"]!.GetValue<int>());
    }

    [Fact] public void BadInputCannotReplaceGoodConfigOrBackup()
    {
        var path=Path.Combine(_root,"config.json"); var store=new ConfigStore(path);
        Assert.Null(store.LoadOrNull());
        store.SaveAtomic("{\"n\":1}"); store.SaveAtomic("{\"n\":2}");
        Assert.Throws<JsonException>(()=>store.SaveAtomic("[]"));
        Assert.Equal(2,store.LoadOrNull()!["n"]!.GetValue<int>());
        Assert.Equal(1,JsonNode.Parse(File.ReadAllText(path+".bak"))!["n"]!.GetValue<int>());
    }

    [Fact] public void DockNameIconAndOrderArePartOfState()
    {
        var a=new DockItemDto("A","a.exe","a","aa",true,true,1); var b=a with { Name="B" };
        Assert.True(StateHub.DockItemsEqual(new[]{a},new[]{a with { }}));
        Assert.False(StateHub.DockItemsEqual(new[]{a},new[]{b}));
        Assert.False(StateHub.DockItemsEqual(new[]{a},new[]{a with {IconDataUri="bb"}}));
        Assert.False(StateHub.DockItemsEqual(new[]{a,b},new[]{b,a}));
    }

    [Fact] public void ManualScanRehashesEvenWhenSourceLengthAndTimestampMatch()
    {
        var input=Directory.CreateDirectory(Path.Combine(_root,"input")).FullName;
        using var s=new FilmstripService(Path.Combine(_root,"frames"));
        var path=Path.Combine(input,"test.webp");
        File.WriteAllBytes(path,new byte[]{1,2,3}); var stamp=File.GetLastWriteTimeUtc(path);
        var old=Assert.Single(s.ScanFolderImages(input));
        File.WriteAllBytes(path,new byte[]{9,8,7}); File.SetLastWriteTimeUtc(path,stamp);
        var updated=Assert.Single(s.ScanFolderImages(input));
        Assert.NotEqual(old.Id,updated.Id);
        Assert.True(File.Exists(Path.Combine(s.FramesDir,old.FileName)));
    }

    [Fact] public async Task FolderSwitchDuringActiveNotificationSchedulesOnlyCurrentTrailingScan()
    {
        var a=Directory.CreateDirectory(Path.Combine(_root,"A")).FullName;
        var b=Directory.CreateDirectory(Path.Combine(_root,"B")).FullName;
        File.WriteAllBytes(Path.Combine(a,"a.webp"),new byte[]{1});
        File.WriteAllBytes(Path.Combine(b,"b.webp"),new byte[]{2});
        using var s=new FilmstripService(Path.Combine(_root,"frames"));
        using var release=new ManualResetEventSlim();
        var first=new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int active=0,max=0;
        s.WatchedPhotosReady+=(folder,gen,photos)=>{
            int n=Interlocked.Increment(ref active); if(n>max) max=n;
            try {
                if(folder==a) {first.TrySetResult(gen); release.Wait(TimeSpan.FromSeconds(8));}
                else if(folder==b) second.TrySetResult(photos.Single().SourceName);
            } finally {Interlocked.Decrement(ref active);}
        };
        s.ConfigureFolderWatcher(a); s.QueueInitialScan();
        var oldGen=await first.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try {
            s.ConfigureFolderWatcher(b);
            for(int i=0;i<20;i++) s.QueueInitialScan();
            Assert.False(s.IsCurrentWatch(a,oldGen));
        } finally {release.Set();}
        Assert.Equal("b.webp",await second.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1,max);
    }
}
