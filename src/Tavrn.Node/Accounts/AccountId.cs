using System.Globalization;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Names an account for as long as the Node exists, also after its username has changed. People never need to see it.
/// </summary>
/// <param name="Value">A random number with at least 7 digits.</param>
internal readonly record struct AccountId(long Value)
{
    public override string ToString()
    {
        return Value.ToString(CultureInfo.InvariantCulture);
    }
}
