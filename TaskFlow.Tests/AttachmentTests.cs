using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.ViewModels.Requests.Attachments;
using TaskFlow.ViewModels.Settings;
using Xunit;

public class AttachmentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tf-attach-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    // A refused delete (here: the company is read-only) keeps the file; an allowed one removes file and entry.
    [Fact]
    public async Task Delete_KeepsTheFile_WhenTheSaveIsRefused()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        int companyId; long attachmentId; string file;
        using (var seed = new AppDbContext(options))
        {
            seed.Database.EnsureCreated();
            var company = new Company { Name = "A" };
            seed.Companies.Add(company);
            seed.SaveChanges();
            var emp = new Employee { CompanyId = company.Id, FirstName = "a", LastName = "b", Email = "e@x" };
            var status = new EmployeeTaskStatus { CompanyId = company.Id, Name = "Pending", IsActive = true };
            var priority = new EmployeeTaskPriority { CompanyId = company.Id, Name = "Normal" };
            seed.AddRange(emp, status, priority);
            seed.SaveChanges();
            var task = new EmployeeTask { CompanyId = company.Id, Title = "t", Description = "", CreatedByEmployeeId = emp.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id };
            seed.EmployeeTasks.Add(task);
            seed.SaveChanges();
            var attachment = new EmployeeTaskAttachment
            {
                CompanyId = company.Id, EmployeeTaskId = task.Id, EmployeeId = emp.Id, OriginalFileName = "plan.pdf", StoredFileName = "x.pdf",
                FilePath = "companies/1/tasks/1/x.pdf", ContentType = "application/pdf", FileSize = 3, UploadedDate = DateTime.UtcNow
            };
            seed.EmployeeTaskAttachments.Add(attachment);
            seed.SaveChanges();
            (companyId, attachmentId) = (company.Id, attachment.Id);
            file = Path.Combine(_root, "companies", "1", "tasks", "1", "x.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "pdf");
        }
        TaskAttachmentService Service(bool readOnly) => new(
            new AppDbContext(options, Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == companyId && u.IsCompanyReadOnly == readOnly)),
            Mock.Of<IWebHostEnvironment>(e => e.ContentRootPath == _root),
            Options.Create(new AttachmentSettings { StorageRoot = _root }));
        var request = new DeleteAttachmentRequest { AttachmentId = attachmentId, CompanyId = companyId };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(readOnly: true).DeleteAsync(request));
        Assert.True(File.Exists(file));

        await Service(readOnly: false).DeleteAsync(request);
        Assert.False(File.Exists(file));
        using var check = new AppDbContext(options);
        Assert.Empty(check.EmployeeTaskAttachments);
    }

    // "Download all data": only this company's rows and files; a cell that looks like a formula is made safe for Excel.
    [Fact]
    public async Task Export_HasOnlyOwnDataAndFiles()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        using var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        int Seed(string company, string title)
        {
            var c = new Company { Name = company };
            db.Companies.Add(c);
            db.SaveChanges();
            var emp = new Employee { CompanyId = c.Id, FirstName = company, LastName = "Boss", Email = $"{company}@x" };
            var status = new EmployeeTaskStatus { CompanyId = c.Id, Name = "Pending", IsActive = true };
            var priority = new EmployeeTaskPriority { CompanyId = c.Id, Name = "Normal" };
            db.AddRange(emp, status, priority);
            db.SaveChanges();
            var task = new EmployeeTask { CompanyId = c.Id, Title = title, Description = "", CreatedByEmployeeId = emp.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id };
            db.EmployeeTasks.Add(task);
            db.SaveChanges();
            db.TimeEntries.Add(new TimeEntry { CompanyId = c.Id, EmployeeTaskId = task.Id, EmployeeId = emp.Id, Hours = 2.5m, WorkDate = new DateTime(2026, 12, 1) });
            var path = $"companies/{c.Id}/tasks/{task.Id}/s.txt";
            db.EmployeeTaskAttachments.Add(new EmployeeTaskAttachment
            {
                CompanyId = c.Id, EmployeeTaskId = task.Id, EmployeeId = emp.Id, OriginalFileName = $"{company}.txt", StoredFileName = "s.txt",
                FilePath = path, ContentType = "text/plain", FileSize = 2, UploadedDate = DateTime.UtcNow
            });
            db.SaveChanges();
            Directory.CreateDirectory(Path.Combine(_root, Path.GetDirectoryName(path)!));
            File.WriteAllText(Path.Combine(_root, path), company);
            return c.Id;
        }
        int acme = Seed("Acme", "=cmd|' /C calc'!A0");
        Seed("Other", "Secret plan");

        using var output = new MemoryStream();
        await CompanyService.WriteExportAsync(db, acme, _root, output);
        output.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(output);
        string Read(string name) { using var r = new StreamReader(zip.GetEntry(name)!.Open()); return r.ReadToEnd(); }

        var tasks = Read("tasks.csv");
        Assert.Contains("\"'=cmd", tasks);
        Assert.DoesNotContain("Secret plan", tasks);
        Assert.Contains("\"Acme Boss\",\"2026-12-01\",\"2.5\"", Read("time.csv"));
        Assert.DoesNotContain("Other", Read("people.csv"));
        var file = Assert.Single(zip.Entries, e => e.FullName.StartsWith("attachments/"));
        Assert.EndsWith("-Acme.txt", file.FullName);
        foreach (var name in new[] { "projects.csv", "sprints.csv", "comments.csv", "attachments.csv" })
            Assert.NotNull(zip.GetEntry(name));
    }

    // Personal data request: refused while active; afterwards no name, email, password or sign-in remains, but the
    // person's time and comments are still there under "Former employee N". Their own export holds only their work.
    [Fact]
    public async Task PersonalData_RemovedButWorkKept_AndExportIsOnlyTheirs()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var c = new Company { Name = "Acme" };
        db.Companies.Add(c);
        db.SaveChanges();
        var user = new ApplicationUser { UserName = "ram@x", Email = "ram@x", FullName = "Ram Thapa", PhoneNumber = "98", PasswordHash = "h", CompanyId = c.Id };
        db.Users.Add(user);
        db.SaveChanges();
        var ram = new Employee { CompanyId = c.Id, FirstName = "Ram", LastName = "Thapa", Email = "ram@x", ApplicationUserId = user.Id };
        var sita = new Employee { CompanyId = c.Id, FirstName = "Sita", LastName = "Rai", Email = "sita@x" };
        var status = new EmployeeTaskStatus { CompanyId = c.Id, Name = "Pending", IsActive = true };
        var priority = new EmployeeTaskPriority { CompanyId = c.Id, Name = "Normal" };
        db.AddRange(ram, sita, status, priority);
        db.SaveChanges();
        EmployeeTask Task(string title, Employee by) => new() { CompanyId = c.Id, Title = title, Description = "", CreatedByEmployeeId = by.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id };
        var ramsTask = Task("Ram's task", ram);
        db.EmployeeTasks.AddRange(ramsTask, Task("Sita's task", sita));
        db.SaveChanges();
        db.TimeEntries.Add(new TimeEntry { CompanyId = c.Id, EmployeeTaskId = ramsTask.Id, EmployeeId = ram.Id, Hours = 3, WorkDate = DateTime.UtcNow.Date });
        db.TaskComments.Add(new TaskComment { CompanyId = c.Id, EmployeeTaskId = ramsTask.Id, CreatedByEmployeeId = ram.Id, Comment = "Done", CreatedDate = DateTime.UtcNow });
        db.TaskWatchers.Add(new TaskWatcher { CompanyId = c.Id, TaskId = ramsTask.Id, EmployeeId = ram.Id });
        db.SaveChanges();

        using (var output = new MemoryStream())
        {
            await CompanyService.WriteExportAsync(db, c.Id, _root, output, ram.Id);
            output.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(output);
            using var r = new StreamReader(zip.GetEntry("tasks.csv")!.Open());
            var tasks = r.ReadToEnd();
            Assert.Contains("Ram's task", tasks);
            Assert.DoesNotContain("Sita's task", tasks);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => CompanyService.RemovePersonalDataAsync(db, user));
        user.IsActive = false;
        var label = await CompanyService.RemovePersonalDataAsync(db, user);
        db.SaveChanges();

        Assert.Equal($"Former employee {ram.Id}", label);
        Assert.Equal(("Former employee", ram.Id.ToString()), (ram.FirstName, ram.LastName));
        Assert.DoesNotContain("ram", (ram.Email + user.Email + user.UserName + user.FullName).ToLowerInvariant().Replace("removed", ""));
        Assert.Null(user.PasswordHash);
        Assert.Null(user.PhoneNumber);
        Assert.Empty(db.TaskWatchers);
        Assert.Single(db.TimeEntries);
        Assert.Single(db.TaskComments);
    }
}
