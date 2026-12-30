using System.Diagnostics;
using System.Xml.Linq;
using LuminaDesk.Services;
using Xunit;

namespace LuminaDesk.Tests;

public class StartupReliabilityTests
{
    const string Sid = "S-1-5-21-1-2-3-1001";
    const string User = @"example\test";
    const string Exe = @"D:\Apps & Tools\LuminaDesk\LuminaDesk.exe";

    [Fact]
    public void TaskXmlRoundTripsActualExecutableAndSid()
    {
        var xml = StartupManager.BuildFastLogonTaskXml(Exe,Sid);
        var state = StartupManager.ParseTask(xml,Sid,User,Exe);
        Assert.NotNull(state);
        Assert.True(state!.Enabled);
        Assert.Equal(Exe,state.Path);
        var root = XDocument.Parse(xml).Root!;
        var ns = root.Name.Namespace;
        Assert.Equal("LeastPrivilege",root.Descendants(ns+"RunLevel").Single().Value);
        Assert.Equal("IgnoreNew",root.Descendants(ns+"MultipleInstancesPolicy").Single().Value);
    }

    [Fact]
    public void RefusesOtherPrincipalsExecutablesOrTriggerUsers()
    {
        var xml = StartupManager.BuildFastLogonTaskXml(Exe,Sid);
        Assert.Null(StartupManager.ParseTask(xml,Sid+"9",User,Exe));
        Assert.Null(StartupManager.ParseTask(xml.Replace("--watchdog","--unrelated"),Sid,User,Exe));
        Assert.Null(StartupManager.ParseTask(xml.Replace("LuminaDesk.exe","unrelated.exe"),Sid,User,Exe));
        var doc=XDocument.Parse(xml); var ns=doc.Root!.Name.Namespace;
        doc.Descendants(ns+"LogonTrigger").Single().Element(ns+"UserId")!.Value="other";
        Assert.Null(StartupManager.ParseTask(doc.ToString(),Sid,User,Exe));
    }

    [Fact]
    public void LegacyQuotedTaskAndRunAreRecognizedButDisabledEntriesAreNotActive()
    {
        var doc=XDocument.Parse(StartupManager.BuildFastLogonTaskXml(Exe,User)); var ns=doc.Root!.Name.Namespace;
        doc.Descendants(ns+"Command").Single().Value="\""+Exe+"\"";
        doc.Descendants(ns+"Settings").Single().Element(ns+"Enabled")!.Value="false";
        Assert.False(StartupManager.ParseTask(doc.ToString(),Sid,User,Exe)!.Enabled);
        Assert.False(StartupManager.ParseRun("\""+Exe+"\" --watchdog",Exe,false)!.Enabled);
        Assert.Null(StartupManager.ParseRun("\""+Exe+"\" --unrelated",Exe,true));
    }

    [Fact]
    public async Task BoundedHelperDrainsLargeStdoutAndStderrWithoutInstallingAnything()
    {
        var info=PowerShell("('o'*120000) | Write-Output; [Console]::Error.Write(('e'*120000))");
        var result=await StartupManager.RunHelperAsync(info,CancellationToken.None,20000);
        Assert.True(result.Trim().Length==120000);
    }

    [Fact]
    public async Task NoOutputAndCancellationAreBothBounded()
    {
        await Assert.ThrowsAsync<TimeoutException>(()=> StartupManager.RunHelperAsync(
            PowerShell("Start-Sleep -Seconds 30"),CancellationToken.None,250));
        using var cts=new CancellationTokenSource(250);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=> StartupManager.RunHelperAsync(
            PowerShell("Start-Sleep -Seconds 30"),cts.Token,10000));
    }

    private static ProcessStartInfo PowerShell(string script)
    {
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"));
        foreach(var arg in new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command",script}) info.ArgumentList.Add(arg);
        return info;
    }
}
