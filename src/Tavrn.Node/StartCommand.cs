namespace Tavrn.Node;

/// <summary>What the program should do.</summary>
internal enum StartCommand
{
    /// <summary>Run the Node.</summary>
    Run,

    /// <summary>Give a locked-out Node Admin a new login.</summary>
    ResetNodeAdmin,

    /// <summary>Bring the Node back from a backup, or from the file of a move.</summary>
    Restore,

    /// <summary>Write everything into one file for another machine.</summary>
    Move,
}
