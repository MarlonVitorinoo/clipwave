using Clipwave.Core.Editing.Project;
using Xunit;

namespace Clipwave.Tests;

public sealed class ProjectHistoryTests
{
    [Fact]
    public void FreshHistory_HasNoUndoOrRedo()
    {
        var history = new ProjectHistory(TestProjects.Project());

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(1, history.Count);
    }

    [Fact]
    public void CommitThenUndoRedo_WalksSnapshots()
    {
        var history = new ProjectHistory(TestProjects.Project());
        var edited = TestProjects.Project();
        edited.Name = "Editado";
        history.Commit(edited);

        Assert.True(history.CanUndo);
        var back = history.Undo();
        Assert.Equal("teste", back.Name);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);

        var forward = history.Redo();
        Assert.Equal("Editado", forward.Name);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void CommitAfterUndo_DropsRedoBranch()
    {
        var history = new ProjectHistory(TestProjects.Project());
        var second = TestProjects.Project();
        second.Name = "segundo";
        history.Commit(second);
        history.Undo();

        var branch = TestProjects.Project();
        branch.Name = "ramo";
        history.Commit(branch);

        Assert.False(history.CanRedo);
        Assert.Equal("ramo", history.Current.Name);
    }

    [Fact]
    public void Limit_DropsOldestSnapshots()
    {
        var history = new ProjectHistory(TestProjects.Project(), limit: 3);
        for (var i = 0; i < 5; i++)
        {
            var project = TestProjects.Project();
            project.Name = $"v{i}";
            history.Commit(project);
        }

        Assert.Equal(3, history.Count);
        Assert.Equal("v4", history.Current.Name);
        history.Undo();
        history.Undo();
        Assert.False(history.CanUndo);
        Assert.Equal("v2", history.Current.Name);
    }

    [Fact]
    public void Current_IsACopy_HistoryIsNotCorrupted()
    {
        var history = new ProjectHistory(TestProjects.Project());

        history.Current.Name = "mutação fora da história";

        Assert.Equal("teste", history.Current.Name);
    }

    [Fact]
    public void UndoWithoutHistory_Throws() =>
        Assert.Throws<InvalidOperationException>(() => new ProjectHistory(TestProjects.Project()).Undo());

    [Fact]
    public void RedoWithoutFuture_Throws() =>
        Assert.Throws<InvalidOperationException>(() => new ProjectHistory(TestProjects.Project()).Redo());

    [Fact]
    public void CommitInvalidProject_ThrowsAndKeepsHistory()
    {
        var history = new ProjectHistory(TestProjects.Project());
        var invalid = TestProjects.Project()
            .With(TestProjects.Track(TrackKind.Video, "V", TestProjects.Media("../fora.mp4", 0, 1)));

        Assert.Throws<ProjectValidationException>(() => history.Commit(invalid));

        Assert.Equal(1, history.Count);
        Assert.False(history.CanUndo);
        Assert.Equal("teste", history.Current.Name);
    }
}
