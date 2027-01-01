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
  invalidUsername: "The username needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  usernameTaken: "This username is already taken.",
  tooManyUsernames: "You can change your username only once a month.",
  ownsServer: "You own a Server. Hand it over or delete it in the app first.",
  lastNodeAdmin: "You are the only Node Admin, so your account cannot be deleted.",
  invalidPassword: "The password needs 12 to 256 characters.",
  authenticatorExpired: "This took too long. Start again and scan the new code. You can delete the old entry in your "
    + "authenticator app.",
  wrongAuthenticatorCode: "The code of the new entry is wrong or too old. Enter the newest one.",
  invalidEmail: "This is not a valid email address.",
  emailTaken: "This email address already belongs to another account on this Node.",
  emailNotSent: "The Node could not send an email to this address. Check it, or try again later.",
  wrongEmailCode: "The code from the email is wrong or too old.",
  tooManyExports: "Other downloads are running at the moment. Please try again in a few minutes.",
};

let ticket = null;
let emailTicket = null;

/**
 * Asks for the second factor, with an explanation if there is one, and makes the change. Returns null if it was not
 * made.
 */
async function change(path, request, explanation)
{
  const code = await askForCode(explanation);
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

onSubmit("change-username", async () =>
{
  if (await change("account/username", { newUsername: valueOf("new-username") }))
  {
    byId("new-username").value = "";
    await refresh();
    showNotice("Your username is changed.");
  }
});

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

onSubmit("add-email", async () =>
{
  const prepared = await change("account/prepare-email", { email: valueOf("new-email").trim() });
  if (prepared)
  {
    emailTicket = prepared.ticket;
    byId("email-code").value = "";
    byId("confirm-email").hidden = false;
    byId("email-code").focus();
    showNotice("The code is on its way.");
  }
});

onSubmit("confirm-email", async () =>
{
  if (await ask("account/email", { ticket: emailTicket, emailCode: valueOf("email-code") }))
  {
    emailTicket = null;
    byId("confirm-email").hidden = true;
    byId("new-email").value = "";
    await refresh();
    showNotice("Your email address is saved.");
  }
});

async function removeEmail()
{
  if (await change("account/remove-email", {}))
  {
    await refresh();
    showNotice("Your email address is deleted.");
  }
}

async function exportData()
{
  const code = await askForCode("The file contains everything that this Node stores about you. Keep it in a safe "
    + "place.");
  if (code !== null && await askForFile("account/export", { code }, "tavrn-data.json"))
  {
    showNotice("Your data is saved as a file.");
  }
}

onSubmit("delete-account", async () =>
{
  const deletesMessages = document.querySelector("input[name=messages]:checked").value === "delete";
  if (await change("account/delete", { deletesMessages }, "This deletes your account."))
  {
    location.replace("/login/#deleted");
  }
});

function showUsername(state)
{
  byId("username").textContent = state.username;
  byId("next-username-change").hidden = !state.nextUsernameChange;
  byId("next-username-date").textContent = state.nextUsernameChange ? showDate(state.nextUsernameChange) : "";
}

function showEmail(state)
{
  byId("email").textContent = state.email ?? "";
  byId("email-shown").hidden = !state.email;
  byId("remove-email").hidden = !state.email;
  byId("add-email").hidden = !state.canAddEmail;
  byId("email-unavailable").hidden = state.canAddEmail;
}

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

  showUsername(state);
  byId("node-name").textContent = state.nodeName;
  byId("account-id").textContent = state.accountId;
  byId("node-admin").hidden = !state.isNodeAdmin;
  byId("backup-code-count").textContent = state.backupCodeCount;
  showSessions(state);
  showEmail(state);
  byId("account").hidden = false;
}

byId("log-out").append(createButton("Log out", logOut));
byId("remove-email").append(createButton("Delete address", removeEmail));
byId("end-others").append(createButton("Log out all other devices", () => endSessions(null)));
byId("export-data").append(createButton("Download my data", exportData));
byId("replace-backup-codes").append(createButton("Create new backup codes", replaceBackupCodes));
byId("prepare-authenticator").append(createButton("Set up a new authenticator app", prepareAuthenticator));
refresh();
