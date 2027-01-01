"use strict";

// The part of the page for Node Admins about backups. The file admin.js names the address and the errors.

const backupProblems =
{
  folderUnusable: "The folder cannot be used. Is its disk connected, and may the Node write there?",
  diskFull: "There is not enough free space.",
  databaseDamaged: "The database itself is damaged. Keep the older backups, and restore the newest one that works.",
  backupDamaged: "The file could not be read back correctly. The disk may be broken.",
};

// How often the page asks while a backup is being made.
const backupPauseMs = 2000;
const bytesPerMegabyte = 1000 * 1000;

function showTime(milliseconds)
{
  return new Date(milliseconds).toLocaleString([], { dateStyle: "medium", timeStyle: "short" });
}

function showSize(bytes)
{
  // Never 0, which would look like an empty file.
  const megabytes = Math.max(bytes / bytesPerMegabyte, 0.1);
  return `${megabytes.toLocaleString([], { maximumFractionDigits: megabytes < 10 ? 1 : 0 })} MB`;
}

function describeBackupProblem({ failure, isOverdue })
{
  if (failure)
  {
    return `The backup on ${showTime(failure.happenedAt)} did not work. ${backupProblems[failure.problem]} `
      + "The Node tries it again every hour.";
  }

  return isOverdue ? "The newest backup is more than two days old." : "";
}

async function refreshBackups()
{
  const state = await ask("/backups");
  if (!state)
  {
    return null;
  }

  const problem = describeBackupProblem(state);
  byId("backup-problem").textContent = problem;
  byId("backup-problem").hidden = problem === "";
  byId("backup-folder-in-use").textContent = state.folder;
  showList("backups", "no-backups", state.backups.map(({ createdAt, sizeBytes }) =>
    createElement("li", `${showTime(createdAt)}, ${showSize(sizeBytes)}`)));
  byId("start-backup").hidden = state.isRunning;
  byId("backup-running").hidden = !state.isRunning;
  if (state.isRunning)
  {
    setTimeout(refreshBackups, backupPauseMs);
  }

  return state;
}

async function showBackupSettings()
{
  const state = await refreshBackups();
  if (state)
  {
    byId("backups-on").checked = state.settings.isOn;
    byId("backup-hour").value = state.settings.hour;
    byId("backup-days").value = state.settings.days;
    byId("backup-weeks").value = state.settings.weeks;
    byId("backup-folder").value = state.settings.folder;
  }
}

async function startBackup()
{
  if (await ask("/backups/start", {}))
  {
    await refreshBackups();
  }
}

onSubmit("backup-settings", async () =>
{
  const settings =
  {
    isOn: byId("backups-on").checked,
    folder: valueOf("backup-folder"),
    hour: Number(valueOf("backup-hour")),
    days: Number(valueOf("backup-days")),
    weeks: Number(valueOf("backup-weeks")),
  };
  const code = await askForCode();
  if (code !== null && await ask("/backups", { settings, code }))
  {
    await refresh();
    showNotice("The settings for backups are saved.");
  }
});

onSubmit("recovery-file", async () =>
{
  const password = passwordOf("recovery-password");
  if (password !== passwordOf("recovery-password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  const code = await askForCode("Whoever has the new file and its password can open all backups and pass themselves off "
    + "as this Node. Keep it in a safe place, but not on this machine.");
  const created = code === null ? null : await ask("/backups/recovery-file", { password, code });
  if (created)
  {
    saveAsFile("tavrn-node-recovery.json", "application/json", created.recoveryFile);
    clearPasswords();
    await refresh();
    showNotice("The new recovery file is saved on your computer. Keep it in a safe place.");
  }
});

byId("start-backup").append(createButton("Back up now", startBackup));
