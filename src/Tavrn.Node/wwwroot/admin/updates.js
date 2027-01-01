"use strict";

// The part of the page for Node Admins about updates. The file admin.js names the address and the errors.

const updateProblems =
{
  unreachable: "The address for new versions does not answer.",
  wrongSignature: "The new version is not signed by Tavrn, so the Node did not touch it. Please report this to the "
    + "Tavrn project.",
  notSuitable: "The new version does not fit to this machine.",
  damagedDownload: "The download was damaged. Please try it again later.",
  cannotSave: "The new version could not be saved. Is the disk full?",
  noBackup: "There was no backup before the update, so nothing was installed. Look at the backups above.",
};

// How often the page asks while a new version is being installed.
const updatePauseMs = 3000;

function describeUpdate({ version, status })
{
  if (status.isInstalling)
  {
    return "The new version is being installed. The Node is gone for about a minute, and this page then continues.";
  }

  if (status.newVersion)
  {
    return `Version ${status.newVersion} of ${showDate(status.publishedAt)} is ready.`;
  }

  return status.checkedAt && status.problem === "none"
    ? `Version ${version} is the newest one. Last look: ${showTime(status.checkedAt)}.`
    : "";
}

function describeUpdateProblem({ status, failedVersion })
{
  if (status.problem !== "none")
  {
    return updateProblems[status.problem];
  }

  return failedVersion
    ? `Version ${failedVersion} did not work on this machine, so the Node has returned to the version before.`
    : "";
}

function showUpdates(state)
{
  const problem = describeUpdateProblem(state);
  byId("version").textContent = state.version;
  byId("updates-impossible").hidden = state.isPossible;
  byId("updates-possible").hidden = !state.isPossible;
  byId("update-problem").textContent = problem;
  byId("update-problem").hidden = problem === "";
  byId("update-status").textContent = describeUpdate(state);

  const buttons = [];
  if (!state.status.isInstalling)
  {
    buttons.push(createButton("Look for a new version", checkForUpdate));
    if (state.status.newVersion)
    {
      buttons.push(createButton(`Install version ${state.status.newVersion}`, () =>
        installUpdate(state.status.newVersion)));
    }
  }

  byId("update-buttons").replaceChildren(...buttons);
}

async function refreshUpdates()
{
  const state = await ask("/updates");
  if (state)
  {
    showUpdates(state);
  }

  return state;
}

async function showUpdateSettings()
{
  const state = await refreshUpdates();
  if (state)
  {
    document.querySelector(`input[name=update-mode][value=${state.settings.mode}]`).checked = true;
    byId("update-hour").value = state.settings.hour;
  }
}

async function checkForUpdate()
{
  const state = await ask("/updates/check", {});
  if (state)
  {
    showUpdates(state);
  }
}

async function installUpdate(version)
{
  const code = await askForCode(`The Node makes a backup and then starts again with version ${version}. Everyone is `
    + "disconnected for about a minute.");
  if (code !== null && await ask("/updates/install", { version, code }))
  {
    await watchUpdate();
  }
}

/** The Node does not answer for a while, which is normal here and no error to show. */
async function watchUpdate()
{
  try
  {
    const response = await fetch(`${apiPath}/updates`);
    if (response.ok)
    {
      const state = await response.json();
      showUpdates(state);
      if (!state.status.isInstalling)
      {
        return;
      }
    }
  }
  catch
  {
    // It is starting at the moment.
  }

  setTimeout(watchUpdate, updatePauseMs);
}

onSubmit("update-settings", () => change("/updates",
{
  mode: document.querySelector("input[name=update-mode]:checked").value,
  hour: Number(valueOf("update-hour")),
}, "The settings for updates are saved."));
