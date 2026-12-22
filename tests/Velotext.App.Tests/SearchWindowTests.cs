// Velotext: tests for the search in the real window (rows built, selection, open folders, focus on far rows).
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Velotext.App.Services;
using Velotext.App.ViewModels;
using Velotext.App.Views;
using Velotext.Core.Model;
using Velotext.Core.RichText;
using Velotext.Core.Settings;
using Velotext.Core.Storage;

namespace Velotext.App.Tests;

/// <summary>
/// A search must stay quick in a large library: the list builds rows only for what is on screen, and the open
/// phrase, the selection and the open folders stay as the user left them.
/// </summary>
public sealed class SearchWindowTests : IDisposable
{
    /// <summary>A few screens of rows (the list keeps some around the visible ones); the library holds 325.</summary>
    private const int MostRowsOnScreen = 100;

    private static readonly string[] s_queries = ["r", "reply", "reply 7-3", "odd"];

    private readonly TestEnvironment _env = new(paths => new JsonFileStore<PhraseLibrary>(paths.LibraryFile, VelotextJsonContext.Default.PhraseLibrary, null).Save(LargeLibrary()));

    public void Dispose() => _env.Dispose();

    private static PhraseLibrary LargeLibrary() => new()
    {
        Items =
        [
            .. Enumerable.Range(1, 25).Select(f => new Folder
            {
                Id = Guid.NewGuid(),
                Name = $"Folder {f}",
                Children = [.. Enumerable.Range(1, 12).Select(p => new Phrase
                {
                    Id = Guid.NewGuid(),
                    Description = $"Reply {f}-{p}",
                    Content = new RichDocument { Blocks = [Paragraph.FromText(p % 2 == 0 ? "even text" : "odd text")] },
                    Triggers = [new AutotextTrigger { Text = $"qz{f:00}{p:00}" }],
                })],
            }),
        ],
    };

    private void WithWindow(Action<MainWindow, MainViewModel> test) => WpfThread.Run(() =>
    {
        using var themeService = new ThemeService(Application.Current);
        themeService.Apply(AppTheme.Dark);
        using var vm = _env.CreateMainViewModel();
        var window = new MainWindow(vm) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, Width = 1120, Height = 740 };
        window.Show();
        Settle(window);
        try
        {
            test(window, vm);
        }
        finally
        {
            window.Close();
        }
    });

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        WindowSnapshot.Pump();
    }

    private static List<TreeViewItem> Rows(DependencyObject parent)
    {
        var rows = new List<TreeViewItem>();
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TreeViewItem row)
            {
                rows.Add(row);
            }

            rows.AddRange(Rows(child));
        }

        return rows;
    }

    private static PhraseViewModel Phrase(MainViewModel vm, string name) => vm.Phrases.Values.Single(p => p.Description == name);

    [Fact]
    public void Search_never_builds_rows_for_the_whole_library() => WithWindow((window, vm) =>
    {
        Assert.InRange(Rows(window.Tree).Count, 5, MostRowsOnScreen);

        foreach (var query in s_queries)
        {
            vm.SearchText = query;
            Settle(window);
            Assert.InRange(Rows(window.Tree).Count, 2, MostRowsOnScreen);
        }

        vm.SearchText = string.Empty;
        Settle(window);
        Assert.InRange(Rows(window.Tree).Count, 5, MostRowsOnScreen);
    });

    [Fact]
    public void Search_shows_only_matches_and_counts_them() => WithWindow((window, vm) =>
    {
        vm.SearchText = "qz0703";
        Settle(window);

        Assert.Equal(["Folder 7", "Reply 7-3"], Rows(window.Tree).Select(r => ((TreeNodeViewModel)r.DataContext).DisplayName));
        Assert.Equal("1 of 300 phrases", vm.PhraseCountText);

        vm.SearchText = string.Empty;
        Assert.Equal("300 phrases", vm.PhraseCountText);
    });

    [Fact]
    public void Search_that_hides_the_open_phrase_keeps_it_open_until_the_user_picks_another() => WithWindow((window, vm) =>
    {
        var open = Phrase(vm, "Reply 1-1");
        vm.OpenPhraseCommand.Execute(open);
        Settle(window);

        vm.SearchText = "qz0703";
        Settle(window);
        Assert.Same(open, vm.SelectedNode);
        Assert.Same(open, vm.EditorPhrase);
        Assert.True(vm.DeleteCommand.CanExecute(null));
        Assert.True(vm.DuplicateCommand.CanExecute(null));

        // Its folder is not in the list and no row is wrongly marked; both rows on screen react to a click.
        var rows = Rows(window.Tree);
        Assert.DoesNotContain(rows, r => r.IsSelected);
        rows[0].IsSelected = true;
        Assert.Equal("Folder 7", vm.SelectedNode?.DisplayName);
        rows[1].IsSelected = true;
        Assert.Equal("Reply 7-3", vm.EditorPhrase?.Description);

        vm.SearchText = string.Empty;
        Settle(window);
        Assert.Equal("Reply 7-3", vm.EditorPhrase?.Description);
        Assert.False(open.IsSelected);
    });

    [Fact]
    public void Clearing_a_search_closes_the_folders_it_opened_except_the_selected_ones() => WithWindow((window, vm) =>
    {
        var folders = vm.TreeRoots.OfType<FolderViewModel>().ToList();
        foreach (var folder in folders)
        {
            folder.IsExpanded = false;
        }

        vm.SearchText = "odd";
        Settle(window);
        Assert.All(folders, f => Assert.True(f.IsExpanded));
        Assert.Empty(vm.CaptureViewState().ExpandedFolderIds.Intersect(folders.Select(f => f.Id)));

        vm.SelectedNode = Phrase(vm, "Reply 4-1");
        vm.SearchText = string.Empty;
        Settle(window);
        Assert.Equal(["Folder 4"], folders.Where(f => f.IsExpanded).Select(f => f.Name));
    });

    [Fact]
    public void Opening_a_phrase_far_down_scrolls_to_its_row_and_selects_it() => WithWindow((window, vm) =>
    {
        var target = Phrase(vm, "Reply 24-11");
        Assert.DoesNotContain(Rows(window.Tree), r => ReferenceEquals(r.DataContext, target));

        vm.OpenPhraseCommand.Execute(target);
        Settle(window);

        var row = Assert.Single(Rows(window.Tree), r => ReferenceEquals(r.DataContext, target));
        Assert.True(row.IsSelected);
        Assert.Same(target, vm.SelectedNode);
        Assert.InRange(Rows(window.Tree).Count, 5, MostRowsOnScreen);
    });

    [Fact]
    public void Edit_during_a_search_is_found_by_a_longer_query() => WithWindow((window, vm) =>
    {
        var phrase = Phrase(vm, "Reply 2-2");
        vm.SelectedNode = phrase;
        vm.SearchText = "zeb";
        Assert.True(vm.HasNoMatches);

        phrase.Description = "Zebra crossing";
        vm.SearchText = "zebra";

        Assert.False(vm.HasNoMatches);
        Assert.True(phrase.IsVisible);
        Settle(window);
        Assert.Contains(Rows(window.Tree), r => ReferenceEquals(r.DataContext, phrase));
    });

    [Fact]
    public void Delete_during_a_search_selects_a_phrase_that_is_shown() => WithWindow((window, vm) =>
    {
        vm.SearchText = "even";
        vm.SelectedNode = Phrase(vm, "Reply 3-4");
        vm.DeleteCommand.Execute(null);
        Settle(window);

        Assert.Equal("Reply 3-6", vm.EditorPhrase?.Description);
        vm.CommitNow(); // the total follows the saved library
        Assert.Equal("149 of 299 phrases", vm.PhraseCountText);
    });

    [Fact]
    public void Unchanged_phrases_keep_their_model_and_changed_ones_get_a_new_one() => WithWindow((_, vm) =>
    {
        var edited = Phrase(vm, "Reply 1-1");
        var other = Phrase(vm, "Reply 1-2");
        var (editedBefore, otherBefore) = (edited.ToModel(), other.ToModel());
        Assert.Same(editedBefore, edited.ToModel());

        edited.Triggers[0].Text = "changed";
        Assert.Equal("changed", Assert.IsType<AutotextTrigger>(((Phrase)edited.ToModel()).Triggers[0]).Text);
        edited.Description = "Renamed";
        Assert.Equal("Renamed", ((Phrase)edited.ToModel()).Description);
        edited.Content = new RichDocument { Blocks = [Paragraph.FromText("new")] };
        Assert.Equal("new", PlainTextRenderer.Render(((Phrase)edited.ToModel()).Content));
        edited.Output = OutputTarget.Clipboard;
        Assert.Equal(OutputTarget.Clipboard, ((Phrase)edited.ToModel()).Output);
        edited.Triggers.RemoveAt(0);
        Assert.Empty(((Phrase)edited.ToModel()).Triggers);

        Assert.Same(otherBefore, other.ToModel());
    });
}
