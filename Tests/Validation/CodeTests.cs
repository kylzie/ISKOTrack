using System.Text.RegularExpressions;
using ISKOTrack.Services;
using Microsoft.AspNetCore.Identity.UI.Services;
using NUnit.Framework;

namespace ISKOTrack.Tests;

public class TestInbox : IEmailSender
{
    public string Recipient { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string Subject { get; private set; } = "";
    public string Body { get; private set; } = "";
    public int Sent { get; private set; }
    public Task SendEmailAsync(string email, string subject, string htmlMessage)
    {
        Recipient = email;
        Subject = subject;
        Body = htmlMessage;
        Code = Regex.Match(htmlMessage, @"[0-9]{6}").Value;
        Sent++;
        return Task.CompletedTask;
    }
}

public class CodeTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [TestCase(EmailCodes.Login)]
    [TestCase(EmailCodes.Registration)]
    public async Task EmailCopyMatchesForBothPurposes(string purpose)
    {
        var inbox = new TestInbox();
        using var codes = new EmailCodes(TimeProvider.System, inbox);

        await codes.SendAsync(purpose, "test@example.org");

        Assert.That(inbox.Subject, Is.EqualTo("iSKOTrack One-time code"));
        Assert.That(inbox.Code, Has.Length.EqualTo(6));
        Assert.That(inbox.Body, Does.Contain("Kamusta! 👋"));
        Assert.That(inbox.Body, Does.Contain($">{inbox.Code}</td>"));
        Assert.That(inbox.Body, Does.Contain(purpose == EmailCodes.Login ? "Sign-in code" : "Registration code"));
        Assert.That(inbox.Body, Does.Contain("Please do not share this code with anyone."));
        Assert.That(inbox.Body, Does.Contain("expire in 5 minutes"));
    }

    [TestCase("ana@iskolarngbayan.pup.edu.ph",true)]
    [TestCase("ANA@ISKOLARNGBAYAN.PUP.EDU.PH",true)]
    [TestCase("ana@iskolarngbayan.pup.edu.ph.test",false)]
    [TestCase("ana@example.org",false)]
    public void StudentDomain(string email, bool expected) =>
        Assert.That(EmailCodes.IsStudentEmail(email), Is.EqualTo(expected));

    [Test]
    public async Task PurposeRecipientAndReplay()
    {
        var inbox = new TestInbox();
        using var codes = new EmailCodes(TimeProvider.System, inbox);
        await codes.SendAsync("login", "test@example.org");
        var code = inbox.Code.Replace(" ", "");

        Assert.That(codes.Consume("registration", "test@example.org", code), Is.False);
        Assert.That(codes.Consume("login", "another@example.org", code), Is.False);
        Assert.That(codes.Consume("login", "test@example.org", code), Is.True);
        Assert.That(codes.Consume("login", "test@example.org", code), Is.False);
    }

    [Test]
    public async Task CooldownAndExpiration()
    {
        var inbox = new TestInbox();
        var clock = new Clock();
        using var codes = new EmailCodes(clock, inbox);
        await codes.SendAsync("login", "a");
        Assert.That(await codes.SendAsync("login", "a"), Is.False);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.That(await codes.SendAsync("login", "a"), Is.True);
        clock.Now = clock.Now.AddMinutes(5);
        Assert.That(codes.Consume("login", "a", inbox.Code), Is.False);
    }

    [Test]
    public async Task ReleaseRestoresCodeButCostsAnAttempt()
    {
        var inbox = new TestInbox();
        using var codes = new EmailCodes(TimeProvider.System, inbox);
        await codes.SendAsync("login", "a");

        codes.Release("login", "a"); // not consumed yet: no effect
        for (var i = 0; i < 4; i++)
        {
            Assert.That(codes.Consume("login", "a", inbox.Code), Is.True);
            Assert.That(codes.Consume("login", "a", inbox.Code), Is.False);
            codes.Release("login", "a");
        }
        Assert.That(codes.Consume("login", "a", inbox.Code), Is.True);
        codes.Release("login", "a");
        Assert.That(codes.Consume("login", "a", inbox.Code), Is.False);
    }

    [Test]
    public async Task FiveAttemptsInvalidateCode()
    {
        var inbox = new TestInbox();
        using var codes = new EmailCodes(TimeProvider.System, inbox);
        await codes.SendAsync("login", "a");
        for (var i = 0; i < 5; i++) codes.Consume("login", "a", "wrong");
        Assert.That(codes.Consume("login", "a", inbox.Code), Is.False);
    }
}
