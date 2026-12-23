using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Services;

/// <summary>The picture of a one-off task, the member's task list on the dashboard and the "done" notice for the author.</summary>
public class OneOffTaskImageAndNoticeTests : IDisposable
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];

    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task<(ApplicationUser Author, ApplicationUser Member, OneOffTaskService AsAuthor, OneOffTaskService AsMember)> FamilyAsync()
    {
        var author = await _host.CreateUserAsync("mama@home.local", displayName: "Máma");
        var member = await _host.CreateUserAsync("petr@home.local", displayName: "Petr");
        return (author, member,
            _host.CreateOneOffTaskService(author.Id, cookieSaysAdmin: false),
            _host.CreateOneOffTaskService(member.Id, cookieSaysAdmin: false));
    }

    // ---- picture ----

    [Fact]
    public async Task APicture_IsSeenByTheMemberTheAuthorAndAdmins_NotByOthers()
    {
        var (author, member, asAuthor, asMember) = await FamilyAsync();
        var other = await _host.CreateUserAsync("eva@home.local", displayName: "Eva");
        var admin = await _host.CreateUserAsync("admin@home.local", displayName: "Správce", role: AppRoles.Admin);

        var task = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", "Hlavně v obýváku", 5, null), new TaskImageUpload(Jpeg, "C:\\fotky\\okno.heic"));
        Assert.NotNull(task.ImageId);

        var seen = await asMember.GetImageAsync(task.Id);
        Assert.NotNull(seen);
        Assert.Equal(Jpeg, seen.Data);
        Assert.Equal("image/jpeg", seen.ContentType);
        Assert.Equal("okno.jpg", seen.FileName); // no folders, and the extension of the real format

        Assert.NotNull(await asAuthor.GetImageAsync(task.Id));
        Assert.NotNull(await _host.CreateOneOffTaskService(admin.Id).GetImageAsync(task.Id));
        Assert.Null(await _host.CreateOneOffTaskService(other.Id, cookieSaysAdmin: false).GetImageAsync(task.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateOneOffTaskService(null).GetImageAsync(task.Id));
    }

    [Fact]
    public async Task OnlyRealPictures_OfAllowedSize_AreAccepted()
    {
        var (_, member, asAuthor, _) = await FamilyAsync();
        var input = new OneOffTaskInput(member.Id, "Okna", null, 5, null);

        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        var refused = await Assert.ThrowsAsync<DomainException>(() => asAuthor.CreateAsync(input, new TaskImageUpload(svg, "x.png")));
        Assert.Equal(TaskImageFormat.RefusedMessage, refused.Message);

        var tooLarge = new byte[TaskImage.MaxBytes + 1];
        Jpeg.CopyTo(tooLarge, 0);
        await Assert.ThrowsAsync<DomainException>(() => asAuthor.CreateAsync(input, new TaskImageUpload(tooLarge, "x.jpg")));
        await Assert.ThrowsAsync<DomainException>(() => asAuthor.CreateAsync(input, new TaskImageUpload([], "x.jpg")));

        // nothing was saved by the refused attempts
        await using var db = _host.DbFactory.CreateDbContext();
        Assert.Equal(0, await db.Activities.CountAsync());
    }

    [Fact]
    public async Task AnAdmin_CanReplaceOrRemoveThePicture_AndDeletingTheTaskDeletesIt()
    {
        var (_, member, asAuthor, _) = await FamilyAsync();
        var admin = await _host.CreateUserAsync("admin@home.local", displayName: "Správce", role: AppRoles.Admin);
        var asAdmin = _host.CreateOneOffTaskService(admin.Id);
        var input = new OneOffTaskInput(member.Id, "Okna", null, 5, null);
        var task = await asAuthor.CreateAsync(input, new TaskImageUpload(Jpeg, "a.jpg"));

        var kept = await asAdmin.UpdateAsync(task.Id, input with { Name = "Okna a parapety" }, task.Version);
        Assert.Equal(task.ImageId, kept.ImageId);

        var replaced = await asAdmin.UpdateAsync(task.Id, input, kept.Version, new TaskImageUpload(Png, "b.png"));
        Assert.NotNull(replaced.ImageId);
        Assert.NotEqual(task.ImageId, replaced.ImageId); // a new address, so no browser shows the cached old one
        Assert.Equal("image/png", (await asAdmin.GetImageAsync(task.Id))!.ContentType);

        var removed = await asAdmin.UpdateAsync(task.Id, input, replaced.Version, removeImage: true);
        Assert.Null(removed.ImageId);
        Assert.Null(await asAdmin.GetImageAsync(task.Id));

        var again = await asAdmin.UpdateAsync(task.Id, input, removed.Version, new TaskImageUpload(Jpeg, "c.jpg"));
        await asAdmin.DeleteAsync(task.Id, again.Version);
        await using var db = _host.DbFactory.CreateDbContext();
        Assert.Equal(0, await db.TaskImages.CountAsync());
    }

    // ---- the member's list ----

    [Fact]
    public async Task TheMember_SeesTheirOpenTasks_WithDetails_OldestFirst()
    {
        var (_, member, asAuthor, asMember) = await FamilyAsync();
        var other = await _host.CreateUserAsync("eva@home.local", displayName: "Eva");

        var first = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", "Řádek 1\nŘádek 2", 5, "CleaningServices"), new TaskImageUpload(Jpeg, "okno.jpg"));
        _host.Time.Advance(TimeSpan.FromMinutes(1));
        var second = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Garáž", null, 3, null));
        await asAuthor.CreateAsync(new OneOffTaskInput(other.Id, "Evin úkol", null, 1, null));

        var mine = await asMember.GetMyOpenTasksAsync();
        Assert.Equal(["Okna", "Garáž"], mine.Select(t => t.Name));
        Assert.Equal(("Řádek 1\nŘádek 2", "Máma", first.ImageId), (mine[0].Description, mine[0].CreatedByName, mine[0].ImageId));
        Assert.Null(mine[1].ImageId);

        // a completed task leaves the list
        await _host.CreateCompletionService(member.Id).RecordAsync(second.Id);
        Assert.Equal(["Okna"], (await asMember.GetMyOpenTasksAsync()).Select(t => t.Name));
    }

    [Fact]
    public async Task SettingOrChangingATask_RefreshesTheOpenDashboards()
    {
        var (_, member, asAuthor, _) = await FamilyAsync();
        var calls = 0;
        _host.Notifier.Changed += () => calls++;

        await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", null, 5, null));

        Assert.Equal(1, calls);
    }

    // ---- the author's notice ----

    [Fact]
    public async Task WhenTheTaskIsDone_TheAuthorIsTold_UntilTheyAcknowledgeIt()
    {
        var (_, member, asAuthor, asMember) = await FamilyAsync();
        var task = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", null, 5, "CleaningServices"));
        Assert.Empty(await asAuthor.GetDoneNoticesAsync());

        await _host.CreateCompletionService(member.Id).RecordAsync(task.Id);

        var notice = Assert.Single(await asAuthor.GetDoneNoticesAsync());
        Assert.Equal((task.Id, "Okna", "Petr", 5), (notice.TaskId, notice.TaskName, notice.DoneByName, notice.StoryPoints));
        Assert.Empty(await asMember.GetDoneNoticesAsync()); // the member is not told about their own work

        // only the author can make it go away
        await asMember.AcknowledgeDoneAsync(task.Id);
        Assert.Single(await asAuthor.GetDoneNoticesAsync());

        await asAuthor.AcknowledgeDoneAsync(task.Id);
        Assert.Empty(await asAuthor.GetDoneNoticesAsync());
        await asAuthor.AcknowledgeDoneAsync(task.Id); // twice (two taps) does no harm
    }

    [Fact]
    public async Task AnUndoneCompletion_TakesTheNoticeBack_AndANewOneIsAnnouncedAgain()
    {
        var (_, member, asAuthor, _) = await FamilyAsync();
        var task = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", null, 5, null));
        var completions = _host.CreateCompletionService(member.Id);

        var done = await completions.RecordAsync(task.Id);
        await completions.UndoAsync(done.Completion.Id);
        Assert.Empty(await asAuthor.GetDoneNoticesAsync());

        done = await completions.RecordAsync(task.Id);
        await asAuthor.AcknowledgeDoneAsync(task.Id);
        await completions.UndoAsync(done.Completion.Id);
        _host.Time.Advance(TimeSpan.FromSeconds(CompletionService.DoubleSubmitSeconds + 1));
        await completions.RecordAsync(task.Id);

        Assert.Single(await asAuthor.GetDoneNoticesAsync());
    }

    [Fact]
    public async Task AnAdminDeletingTheEntry_ResetsTheNoticeToo()
    {
        var (_, member, asAuthor, _) = await FamilyAsync();
        var admin = await _host.CreateUserAsync("admin@home.local", displayName: "Správce", role: AppRoles.Admin);
        var task = await asAuthor.CreateAsync(new OneOffTaskInput(member.Id, "Okna", null, 5, null));
        var done = await _host.CreateCompletionService(member.Id).RecordAsync(task.Id);
        await asAuthor.AcknowledgeDoneAsync(task.Id);

        await using (var db = _host.DbFactory.CreateDbContext())
        {
            var version = (await db.ActivityCompletions.SingleAsync(c => c.Id == done.Completion.Id)).Version;
            await _host.CreateEntryAdminService(admin.Id).DeleteAsync(done.Completion.Id, version);
        }

        await using var check = _host.DbFactory.CreateDbContext();
        Assert.Null((await check.Activities.SingleAsync(a => a.Id == task.Id)).CompletionSeenAtUtc);
    }

    [Fact]
    public async Task ATaskSetForYourself_IsNotAnnounced()
    {
        var (author, _, asAuthor, _) = await FamilyAsync();
        var task = await asAuthor.CreateAsync(new OneOffTaskInput(author.Id, "Okna", null, 5, null));

        await _host.CreateCompletionService(author.Id).RecordAsync(task.Id);

        Assert.Empty(await asAuthor.GetDoneNoticesAsync());
    }
}

public class TaskImageFormatTests
{
    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDB }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x3C, 0x73, 0x76, 0x67 }, null)] // <svg
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, null)] // RIFF WAVE
    [InlineData(new byte[0], null)]
    public void Detect_RecognisesOnlySupportedPictures(byte[] data, string? expected) =>
        Assert.Equal(expected, TaskImageFormat.Detect(data)?.ContentType);

    [Theory]
    [InlineData("foto.HEIC", ".jpg", "foto.jpg")]
    [InlineData("../../etc/passwd", ".png", "passwd.png")]
    [InlineData("a\"b;c.jpg", ".jpg", "a_b_c.jpg")]
    [InlineData("", ".jpg", "obrazek.jpg")]
    [InlineData(null, ".gif", "obrazek.gif")]
    public void CleanFileName_GivesASafeNameWithTheRealExtension(string? name, string extension, string expected) =>
        Assert.Equal(expected, TaskImageFormat.CleanFileName(name, extension));

    [Fact]
    public void CleanFileName_IsLimitedInLength()
    {
        var name = TaskImageFormat.CleanFileName(new string('x', 500) + ".jpg", ".jpg");
        Assert.Equal(TaskImage.FileNameMaxLength, name.Length);
        Assert.EndsWith(".jpg", name);
    }
}
