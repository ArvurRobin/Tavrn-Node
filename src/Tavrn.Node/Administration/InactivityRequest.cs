namespace Tavrn.Node.Administration;

/// <summary>Changes after how many months without use an account is deleted.</summary>
internal sealed record InactivityRequest(int Months);
