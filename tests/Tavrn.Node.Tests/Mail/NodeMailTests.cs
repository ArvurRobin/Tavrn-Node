using System.Net;
using System.Net.Sockets;
using Tavrn.Node.Mail;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Mail;

public sealed class NodeMailTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Send_WithoutAMailServer_SaysSo()
    {
        Assert.Equal(MailResult.NotSetUp, await SendAsync("anna@example.org"));
    }

    [Fact]
    public async Task Send_DeliversPlainTextAndRevealsNothingAboutTheMachine()
    {
        await using var server = new TestMailServer();
        await SaveAsync(server.Port, TestMailServer.Username, TestMailServer.Password);

        Assert.Equal(MailResult.Sent, await SendAsync("anna@example.org"));

        string message = Assert.Single(server.Messages);
        Assert.Contains("To: anna@example.org", message, StringComparison.Ordinal);
        Assert.Contains("From: Tavrn Node <node@example.org>", message, StringComparison.Ordinal);
        Assert.Contains("Date: Fri, 15 Jan 2027 12:00:00 +0000", message, StringComparison.Ordinal);
        Assert.Contains("Content-Type: text/plain", message, StringComparison.Ordinal);
        Assert.Contains("Auto-Submitted: auto-generated", message, StringComparison.Ordinal);
        Assert.Contains("EHLO example.org", server.Commands);
        Assert.All(
            [message, .. server.Commands],
            text => Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(TestMailServer.Username, "wrong", "anna@example.org", MailResult.LoginRefused)]
    [InlineData(TestMailServer.Username, TestMailServer.Password, "nobody@example.org", MailResult.Refused)]
    public async Task Send_WhatTheMailServerRefuses_SaysWhy(
        string username,
        string password,
        string recipient,
        object expected)
    {
        await using var server = new TestMailServer();
        await SaveAsync(server.Port, username, password);

        Assert.Equal(expected, await SendAsync(recipient));
        Assert.Empty(server.Messages);
    }

    [Theory]
    [InlineData(MailEncryption.StartTls, false)]
    [InlineData(MailEncryption.Tls, true)]
    public async Task Send_WithoutTrustworthyEncryption_NeverSendsThePassword(object encryption, bool hasOwnCertificate)
    {
        await using var server = new TestMailServer { HasOwnCertificate = hasOwnCertificate };
        await SaveAsync(
            server.Port,
            TestMailServer.Username,
            TestMailServer.Password,
            (MailEncryption)encryption);

        Assert.Equal(MailResult.NotEncrypted, await SendAsync("anna@example.org"));
        Assert.DoesNotContain(
            server.Commands,
            command => command.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Send_ToAServerThatDoesNotAnswer_SaysSo()
    {
        await SaveAsync(FindFreePort(), username: "", password: "");

        Assert.Equal(MailResult.Unreachable, await SendAsync("anna@example.org"));
    }

    [Fact]
    public async Task Settings_SurviveARestartButThePasswordIsOnlyStoredEncrypted()
    {
        await SaveAsync(25, "node", "secret password");
        MailSettings? saved = _test.Mail.Settings;
        await _test.Mail.LoadAsync(TestEnd);

        Assert.NotNull(saved);
        Assert.Equal(saved, _test.Mail.Settings);
        string everything = (string)await _test.ReadAsync("SELECT group_concat(value) FROM node_settings", TestEnd);
        Assert.DoesNotContain("secret password", everything, StringComparison.Ordinal);
        Assert.DoesNotContain(
            Convert.ToBase64String("secret password"u8),
            everything,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_DeletesAllSettings()
    {
        long before = (long)await _test.ReadAsync("SELECT COUNT(*) FROM node_settings", TestEnd);
        await SaveAsync(25, "node", "secret password");

        await _test.Mail.RemoveAsync(TestEnd);

        Assert.Null(_test.Mail.Settings);
        Assert.Equal(before, await _test.ReadAsync("SELECT COUNT(*) FROM node_settings", TestEnd));
    }

    private static int FindFreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private Task<MailResult> SendAsync(string recipient)
    {
        return _test.Mail.SendAsync((nodeName, _) => MailTexts.Test(recipient, nodeName), TestEnd);
    }

    private Task SaveAsync(
        int port,
        string username,
        string password,
        MailEncryption encryption = MailEncryption.None)
    {
        return _test.SetUpMailAsync(port, username, password, encryption, TestEnd);
    }
}
