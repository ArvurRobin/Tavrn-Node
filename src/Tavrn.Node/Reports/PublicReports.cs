using System.Net;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Mail;
using Tavrn.Node.Servers;
using Tavrn.Node.SignUp;

namespace Tavrn.Node.Reports;

/// <summary>
/// Takes reports from people without an account. Only a Node with open sign-up needs that, because its content can be
/// seen by everyone.
/// </summary>
internal sealed class PublicReports
{
    public const int LongestPlace = 500;
    public const int LongestReason = 4000;
    public const int LongestName = 100;

    private const int MostPerAddress = 5;

    // Protects the disk. Nobody could work through more than that anyway.
    private const int MostWaiting = 1000;

    private static readonly TimeSpan s_period = TimeSpan.FromHours(1);

    private readonly Database _database;
    private readonly SignUpPolicy _signUp;
    private readonly NodeMail _mail;
    private readonly TimeProvider _time;
    private readonly AddressLimit _addressLimit;

    public PublicReports(Database database, SignUpPolicy signUp, NodeMail mail, TimeProvider time)
    {
        _database = database;
        _signUp = signUp;
        _mail = mail;
        _time = time;
        _addressLimit = new AddressLimit(MostPerAddress, s_period, time);
    }

    /// <summary>Whether the public form can be used at the moment.</summary>
    public bool IsOpen => _signUp.Current.Mode == SignUpMode.Open;

    /// <summary>Saves a report for the Node Admins, and confirms it by email if possible.</summary>
    public async Task<(PublicReportError Error, PublicReportResult? Result)> AddAsync(
        PublicReportRequest request,
        IPAddress address,
        CancellationToken cancellationToken)
    {
        if (!IsOpen)
        {
            return (PublicReportError.NotPublic, null);
        }

        (PublicReportError error, PublicReport? report) = Check(request);
        if (report is null)
        {
            return (error, null);
        }

        if (!_addressLimit.TryCount(address))
        {
            return (PublicReportError.TooManyReports, null);
        }

        bool isSaved = await _database.WriteAsync(
            connection => PublicReportStore.Add(connection, report, MostWaiting),
            cancellationToken);
        if (!isSaved)
        {
            return (PublicReportError.TooManyReports, null);
        }

        return (PublicReportError.None, new PublicReportResult(await ConfirmAsync(report, cancellationToken)));
    }

    private (PublicReportError Error, PublicReport? Report) Check(PublicReportRequest request)
    {
        string? place = EnteredText.TidyText(request.Place, LongestPlace);
        string? reason = EnteredText.TidyText(request.Reason, LongestReason);
        string? name = EnteredText.TidyText(request.Name, LongestName);
        if (place is null or "" || reason is null or "" || name is null || !request.IsHonest)
        {
            return (PublicReportError.InvalidReport, null);
        }

        string email = request.Email.Trim();
        if (email != "" && !EmailAddress.IsAllowed(email))
        {
            return (PublicReportError.InvalidEmail, null);
        }

        long now = _time.GetUtcNow().ToUnixTimeMilliseconds();
        return (PublicReportError.None, new PublicReport(place, reason, name, email, now));
    }

    private async Task<bool> ConfirmAsync(PublicReport report, CancellationToken cancellationToken)
    {
        if (report.Email == "")
        {
            return false;
        }

        MailResult result = await _mail.SendAsync(
            (nodeName, nodeAddress) => MailTexts.ReportReceived(report.Email, nodeName, nodeAddress),
            cancellationToken);
        return result == MailResult.Sent;
    }
}
