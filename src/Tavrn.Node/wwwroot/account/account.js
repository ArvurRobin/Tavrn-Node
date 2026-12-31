"use strict";

// Shows people their own account. Every change to it needs the second factor again. The file steps.js must be loaded
// first.

const apiPath = "/api/";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so your account is closed here. Open this page "
    + "in the home network of the Node or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  notAllowed: "The Node refused the request. Please reload the page.",
  wrongCode: "The code is wrong or was used before. Each one works only once, so wait for the next one.",
  tooManyTries: "There were too many wrong codes. Please try again in {wait}.",
  invalidPassword: "The password needs 12 to 256 characters.",
  authenticatorExpired: "This took too long. Start again and scan the new code. You can delete the old entry in your "
    + "authenticator app.",
  wrongAuthenticatorCode: "The code of the new entry is wrong or too old. Enter the newest one.",
};

let ticket = null;

/** Asks for the second factor and makes the change. Returns null if it was not made. */
async function change(path, request)
{
  const code = await askForCode();
  return code === null ? null : await ask(path, { ...request, code });
}

function showSessions(state)
{
  const items = state.sessions.map((session) =>
  {
    const isCurrent = session.id === state.currentSessionId;
    const dates = `Logged in on ${showDate(session.createdAt)}, last used on ${showDate(session.lastUsedAt)}`;
    const item = createElement("li", createElement("strong", session.deviceName), isCurrent ? " (this device)" : "",
      createElement("br"), dates);
    if (!isCurrent)
    {
      item.append(createElement("br"), createButton("Log out", () => endSessions(session.id)));
    }

    return item;
  });
  byId("sessions").replaceChildren(...items);
  byId("end-others").hidden = state.sessions.length < 2;
}

async function endSessions(sessionId)
{
  if (await change("account/end-sessions", { sessionId }))
  {
    await refresh();
    showNotice(sessionId === null ? "All other devices are logged out." : "The device is logged out.");
  }
}

onSubmit("change-password", async () =>
{
  if (passwordOf("password") !== passwordOf("password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  if (await change("account/password", { newPassword: passwordOf("password") }))
  {
    clearPasswords();
    await refresh();
    showNotice("Your password is changed, and all other devices are logged out.");
  }
});

async function replaceBackupCodes()
{
  const answer = await change("account/backup-codes", {});
  if (answer)
  {
    showBackupCodes(answer.backupCodes);
    byId("new-backup-codes").hidden = false;
    await refresh();
  }
}

async function prepareAuthenticator()
{
  const prepared = await ask("account/prepare-authenticator", {});
  if (prepared)
  {
    ticket = prepared.ticket;
    showAuthenticator(prepared.authenticator);
    byId("change-authenticator").hidden = false;
  }
}

onSubmit("change-authenticator", async () =>
{
  if (await change("account/authenticator", { ticket, newCode: valueOf("authenticator-code") }))
  {
    ticket = null;
    byId("change-authenticator").hidden = true;
    showNotice("The new authenticator app is set up. You can delete the old entry.");
  }
});

async function logOut()
{
  if (await ask("logout", {}))
  {
    location.replace("/login/");
  }
}

async function refresh()
{
  const state = await ask("account");
  if (!state)
  {
    return;
  }

  byId("username").textContent = state.username;
  byId("node-name").textContent = state.nodeName;
  byId("node-admin").hidden = !state.isNodeAdmin;
  byId("backup-code-count").textContent = state.backupCodeCount;
  showSessions(state);
  byId("account").hidden = false;
}

byId("log-out").append(createButton("Log out", logOut));
byId("end-others").append(createButton("Log out all other devices", () => endSessions(null)));
byId("replace-backup-codes").append(createButton("Create new backup codes", replaceBackupCodes));
byId("prepare-authenticator").append(createButton("Set up a new authenticator app", prepareAuthenticator));
refresh();
