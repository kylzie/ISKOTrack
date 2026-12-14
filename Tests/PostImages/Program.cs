using System.Security.Claims;
using ISKOTrack.Data;
using ISKOTrack.Models;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Http;

var root = Path.Combine(Path.GetTempPath(), "isko-secure-test-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
await connection.OpenAsync();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
    ApplicationName = typeof(PrivateDocumentAccessMiddleware).Assembly.GetName().Name,
    ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot")
});
builder.Logging.ClearProviders();
builder.WebHost.UseTestServer();
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connection));
builder.Services.AddDefaultIdentity<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddControllersWithViews();
var app = builder.Build();
app.UseMiddleware<PrivateDocumentAccessMiddleware>();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.Use(async (context, next) => {
    var id = context.Request.Headers["TestUser"].ToString();
    if (id != "")
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Name, id),
            new Claim(ClaimTypes.Role, id == "admin" ? "Admin" : "Student")
        }, IdentityConstants.ApplicationScheme));
    await next(context);
});
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
await app.StartAsync();
await using var scope = app.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
await db.Database.EnsureCreatedAsync();
db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
await db.SaveChangesAsync();
var client = app.GetTestClient();
client.DefaultRequestHeaders.Add("TestUser","admin");
var guest = app.GetTestClient();
var student = app.GetTestClient();
student.DefaultRequestHeaders.Add("TestUser","alice");
int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {++passed}: {name}");
}

using var picture = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(32,24);
using var png = new MemoryStream();
using var jpg = new MemoryStream();
SixLabors.ImageSharp.ImageExtensions.SaveAsPng(picture, png);
SixLabors.ImageSharp.ImageExtensions.SaveAsJpeg(picture, jpg);
foreach (var kind in new[] {"Scholarships","Announcements"})
{
    var path = "/" + kind;
    var isScholarship = kind == "Scholarships";
    var photo = path + "/Photo/1";
    var edit = path + "/Edit/1";
    async Task<int> Submit(string route, byte[]? data = null, string filename = "image.png", bool remove = false)
    {
        var page = await client.GetAsync(route);
        var html = await page.Content.ReadAsStringAsync();
        var token = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        if ((!route.Contains("Delete") && !html.Contains("multipart/form-data")) || token == "") throw new Exception(route);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(token), "__RequestVerificationToken");
        form.Add(new StringContent("Sample"), "Title");
        form.Add(new StringContent("Sample"), "Body");
        form.Add(new StringContent("School"), "Provider");
        form.Add(new StringContent("2030-01-01"), "Deadline");
        form.Add(new StringContent("Active"), "PublicationStatus");
        form.Add(new StringContent("1"), isScholarship ? "ScholarshipId" : "AnnouncementId");
        if (data != null) form.Add(new ByteArrayContent(data), "image", filename);
        if (remove) form.Add(new StringContent("true"), "removeImage");
        using var req = new HttpRequestMessage(HttpMethod.Post,route) {Content = form};
        req.Headers.Add("Cookie",page.Headers.GetValues("Set-Cookie").First().Split(';')[0]);
        using var result = await client.SendAsync(req);
        return (int)result.StatusCode;
    }
    Check(await Submit(path+"/Create",png.ToArray()) == 302, kind+" create");
    Check((await client.GetStringAsync(path)).Contains(photo), "list");
    Check((await client.GetStringAsync(path+"/Details/1")).Contains(photo), "details");
    var original = await student.GetByteArrayAsync(photo);
    Check(System.Text.Encoding.ASCII.GetString(original,8,4)=="WEBP","student image");
    Check((await guest.GetAsync(photo)).IsSuccessStatusCode == isScholarship,"guest access");
    Check(!(await student.GetAsync(edit)).IsSuccessStatusCode, "student cannot edit");
    Check(await Submit(edit)==302 && original.SequenceEqual(await client.GetByteArrayAsync(photo)), "preserve");
    Check(await Submit(edit,[1,2,3])==200,"corrupt");
    Check(await Submit(edit,png.ToArray(),"fake.jpg")==200,"mismatch");
    Check(await Submit(edit,new byte[5242881])==200,"size");
    Check(await Submit(edit,png.ToArray(),remove:true)==200,"conflicting input");
    Check(original.SequenceEqual(await client.GetByteArrayAsync(photo)), "unchanged after rejection");
    Check(await Submit(edit,jpg.ToArray(),"file.jpeg")==302 && await db.PostImages.CountAsync()==1, "replace");
    Check(await Submit(edit,remove:true)==302 && await db.PostImages.CountAsync()==0, "remove");
    Check((int)(await client.GetAsync(photo)).StatusCode==404, "missing");
    Check(await Submit(edit,png.ToArray())==302, "restore");
    if (isScholarship)
    {
        var post = await db.Scholarships.SingleAsync();
        post.PublicationStatus = "Draft";
        await db.SaveChangesAsync();
        Check((int)(await student.GetAsync(photo)).StatusCode==404 && (await client.GetAsync(photo)).IsSuccessStatusCode, "draft access");
    }
    Check(await Submit(path+"/Delete/1")==302 && await db.PostImages.CountAsync()==0, "delete");
    Check(await Submit(path+"/Create")==302 && await db.PostImages.CountAsync()==0, "optional");
}
await app.StopAsync();
Directory.Delete(root,true);
Console.WriteLine($"{passed} checks passed.");
