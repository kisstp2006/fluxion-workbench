// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Editor.Api;
using Fluxion.Plugins.Kernel;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace Fluxion.Workbench.Tests;

/// <summary>What the plugin that waits asks for, as another one gives it.</summary>
public sealed class ToySteps : IHasSteps
{
    public ISteps? Steps => null;
}

/// <summary>Cannot do without what another plugin gives.</summary>
public sealed class ToyThatWaits : EditorPlugin
{
    public override void Start(IEditorContext editor) => editor.Service<IHasSteps>();
}

/// <summary>Fails for as long as it is told to.</summary>
public sealed class ToyThatFails : EditorPlugin
{
    /// <summary>Said to the whole program, as a plugin is loaded beside the DLL of the tests.</summary>
    public const string Fails = "toy.fails";

    public override void Start(IEditorContext editor)
    {
        if (AppContext.GetData(Fails) is true) throw new InvalidOperationException("it did not start");
    }
}

public sealed class ToyRoom : Panel
{
    public override void Draw(PanelUi ui) => ui.Text("Room");
}

/// <summary>The ways back to what is gone with a plugin, and what is asked before one goes.</summary>
static class PluginWaysTests
{
    private const string Giver = "giver", Waiter = "waiter", OnTop = "on-top", Failing = "failing", OnFailing = "on-failing", Beside = "beside", Unread = "unread";
    private const string WaitersRoom = Waiter + ".room", OnTopRoom = OnTop + ".room", FailingRoom = Failing + ".room", OnFailingRoom = OnFailing + ".room";

    public static void Run() => Check.InFolder(folder =>
    {
        var plugins = Path.Combine(folder, "plugins");
        var version = PluginVersion.Parse("1.0.0");
        Add(plugins, new() { Id = Giver, Title = "Giver", Rows = [new("service", Giver + ".steps", typeof(ToySteps).FullName!, new Dictionary<string, string> { ["gives"] = typeof(IHasSteps).FullName! }, null, null)] });
        Add(plugins, new() { Id = Waiter, Title = "Waiter", Start = typeof(ToyThatWaits).FullName, Rows = [Room(WaitersRoom)] });
        Add(plugins, new() { Id = OnTop, Needs = new Dictionary<string, PluginVersion> { [Waiter] = version }, Rows = [Room(OnTopRoom)] });
        Add(plugins, new() { Id = Failing, Title = "Failing", Start = typeof(ToyThatFails).FullName, Rows = [Room(FailingRoom)] });
        Add(plugins, new() { Id = OnFailing, Needs = new Dictionary<string, PluginVersion> { [Failing] = version }, Rows = [Room(OnFailingRoom)] });
        Add(plugins, new() { Id = Beside, Words = "words", Rows = [new("panel", Beside + ".bench", typeof(ToyRoom).FullName!, new Dictionary<string, string> { ["keyPlace"] = "bench" }, null, null)] });
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(plugins, Beside, "words")).FullName, "en.json"), """{ "place.bench": "at the bench" }""");
        var unread = Path.Combine(Directory.CreateDirectory(Path.Combine(plugins, Unread)).FullName, PluginCard.FileName);
        File.WriteAllText(unread, """{ "id": "unread", "title" }""");
        using var shell = new Shell(new ShellOptions { Title = "Test", Offscreen = true, Software = true, Width = 1400, Height = 900, UserFolder = Path.Combine(folder, "user"), Plugins = new() { Folders = [new(plugins, FromSource: true, Ours: false)] } });
        Check.Same(shell.TitleOfKeyPlace("bench"), "at the bench", "a panel names its place of keys, though no command is of it yet");
        Closed(shell);
        Waits(shell);
        Fails(shell);
        ReadsAgain(shell, unread);
        Offers(shell);
        Asks(shell);
    });

    private static RowCard Room(string id) => new("panel", id, typeof(ToyRoom).FullName!, new Dictionary<string, string> { ["title"] = "Room", ["icon"] = "cube" }, null, null);

    /// <summary>Puts this very DLL into a folder as a plugin that has what its card says and nothing else.</summary>
    internal static void Add(string plugins, PluginCard card)
    {
        var (dll, plugin) = (typeof(ToySteps).Assembly.Location, Directory.CreateDirectory(Path.Combine(plugins, card.Id)).FullName);
        File.Copy(dll, Path.Combine(plugin, Path.GetFileName(dll)));
        (card with { Dll = Path.GetFileName(dll) }).Write(Path.Combine(plugin, PluginCard.FileName));
    }

    private static void Closed(Shell shell)
    {
        var host = shell.Plugins;
        Check.True(host.IsClosedWith(Waiter, Waiter), "itself");
        Check.True(host.IsClosedWith(OnTop, Waiter), "what is built on it");
        Check.True(host.IsClosedWith(Waiter, Giver), "what holds something of it");
        Check.True(host.IsClosedWith(OnTop, Giver), "and what is built on that");
        Check.True(!host.IsClosedWith(Giver, Waiter) && !host.IsClosedWith(Waiter, Beside), "and nothing else");
    }

    private static void Waits(Shell shell)
    {
        shell.Open(OnTopRoom);
        shell.Open(WaitersRoom);
        shell.SwitchPlugin(Giver, on: false);
        Frames(shell);
        Check.Same(StateOf(shell, Waiter), PluginStatus.Waiting);
        Check.Same(shell.WhyNotOn(Waiter), "Waiter waits for what Giver gives");
        Check.True(!shell.Plugins.IsClosedWith(Waiter, Giver), "one that does not run is closed with nothing");
        Check.True(BoxOf(shell, WaitersRoom, "on." + Giver) is not null && BoxOf(shell, WaitersRoom, "on") is null, "the way back is by the one that it waits for");
        Click(shell, WaitersRoom, "on." + Giver);
        Check.True(StateOf(shell, Giver) == PluginStatus.On && StateOf(shell, Waiter) == PluginStatus.On && shell.Open(WaitersRoom)?.GetType().Name == nameof(ToyRoom), "both are there again");

        shell.SwitchPlugin(Giver, on: false);
        shell.Open(OnTopRoom);
        Frames(shell);
        Check.Same(shell.WhyNotOn(OnTop), "on-top waits for what Waiter gives");
        Click(shell, OnTopRoom, "on." + Giver);
        Check.True(StateOf(shell, OnTop) == PluginStatus.On && shell.Open(OnTopRoom)?.GetType().Name == nameof(ToyRoom), "one that waits for another that waits itself leads to what both lack");
    }

    /// <summary>One that fails can be tried again where its panel was, and where that of another is that needs it.</summary>
    private static void Fails(Shell shell)
    {
        foreach (var (room, button) in ((string, string)[])[(FailingRoom, "again"), (OnFailingRoom, "again." + Failing)])
        {
            shell.Open(room);
            AppContext.SetData(ToyThatFails.Fails, true);
            shell.SwitchPlugin(Failing, on: false);
            shell.SwitchPlugin(Failing, on: true);
            Frames(shell);
            Check.True(StateOf(shell, Failing) == PluginStatus.Broken && StateOf(shell, OnFailing) == PluginStatus.Waiting && BoxOf(shell, room, button) is not null, "it can be tried again in " + room);
            AppContext.SetData(ToyThatFails.Fails, false);
            Click(shell, room, button);
            Check.True(StateOf(shell, Failing) == PluginStatus.On && shell.Open(room)?.GetType().Name == nameof(ToyRoom), "it starts by now, tried from " + room);
            foreach (var notice in shell.Notices.ToArray()) shell.PutAway(notice);
        }
    }

    /// <summary>A plugin whose card has a mistake is called by its folder until that is mended.</summary>
    private static void ReadsAgain(Shell shell, string card)
    {
        var folder = Path.GetDirectoryName(card)!;
        Check.Same(StateOf(shell, folder), PluginStatus.Broken);
        Check.True(shell.MaySwitchOff(folder), "nobody says that nothing works without it");
        shell.SwitchPlugin(folder, on: true);
        Check.Same(StateOf(shell, folder), PluginStatus.Broken, "it is as it was");
        new PluginCard { Id = Unread }.Write(card);
        shell.SwitchPlugin(folder, on: true);
        Check.Same(StateOf(shell, Unread), PluginStatus.On, "one that is tried again after its card was mended");
    }

    /// <summary>What cannot be done for want of a service is told of, with the way to it.</summary>
    private static void Offers(Shell shell)
    {
        const string Words = "There are no steps.";
        shell.SwitchPlugin(Giver, on: false);
        shell.NotifyWithout<IHasSteps>(Words);
        Frames(shell);
        Click(shell, InNotice(shell, Words, "act"));
        Check.True(StateOf(shell, Giver) == PluginStatus.On && !shell.Notices.Any(), "the one that gives it is on");
        shell.NotifyWithout<ISteps>(Words);
        Frames(shell);
        Check.True(shell.Notices.Single() == Words && InNotice(shell, Words, "act") is null, "nothing is offered where no plugin has it");
        shell.PutAway(Words);
    }

    private static void Asks(Shell shell)
    {
        const string Yes = "answer.0", No = "answer.1";
        shell.EndsWithPlugin.Add(id => shell.Plugins.IsClosedWith(Waiter, id) ? "What was begun ends." : null);
        shell.SwitchPlugin(Beside, on: false);
        Check.Same(StateOf(shell, Beside), PluginStatus.Off, "one that nothing ends with");
        shell.SwitchPlugin(Giver, on: false);
        Frames(shell);
        Check.True(InDialog(shell, Yes) is not null && StateOf(shell, Giver) == PluginStatus.On, "the person is asked first");
        Click(shell, InDialog(shell, No));
        Check.True(InDialog(shell, Yes) is null && StateOf(shell, Giver) == PluginStatus.On, "and may leave it as it is");
        shell.SwitchPlugin(Giver, on: false);
        Frames(shell);
        Click(shell, InDialog(shell, Yes));
        Check.True(StateOf(shell, Giver) == PluginStatus.Off && StateOf(shell, Waiter) == PluginStatus.Waiting, "or have it done");
        shell.SwitchPlugin(Giver, on: true);
        Check.Same(StateOf(shell, Waiter), PluginStatus.On, "nothing that ran ends where it is switched on");
    }

    private static PluginStatus StateOf(Shell shell, string plugin) => shell.Plugins.Order.States[plugin].Status;

    private static Box? BoxOf(Shell shell, string panel, string id)
    {
        using var scope = shell.Ui.Scope(shell.Layout.Find(panel)!.Key);
        return shell.Ui.BoxOf(id);
    }

    private static Box? InDialog(Shell shell, string id)
    {
        using var scope = shell.Ui.Scope("dialog");
        return shell.Ui.BoxOf(id);
    }

    private static Box? InNotice(Shell shell, string words, string id)
    {
        using var scope = shell.Ui.Scope("notice." + words);
        return shell.Ui.BoxOf(id);
    }

    private static void Click(Shell shell, string panel, string id) => Click(shell, BoxOf(shell, panel, id));

    private static void Click(Shell shell, Box? button)
    {
        var box = button ?? throw new Exception("there is no such button");
        shell.PointerMoved(box.X + box.Width / 2, box.Y + box.Height / 2);
        shell.PointerButton(MouseButton.Left, true);
        shell.PointerButton(MouseButton.Left, false);
        Frames(shell);
    }

    private static void Frames(Shell shell)
    {
        for (var count = 0; count < 3; count++) shell.Frame();
    }
}
