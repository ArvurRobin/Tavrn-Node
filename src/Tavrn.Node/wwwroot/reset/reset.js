"use strict";

// Leads people to a new login after a Node Admin has reset the old one. Nothing is stored in the browser, and the
// password is sent only once, with the last step. The file steps.js must be loaded first.

const apiPath = "/reset/api/";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so you cannot choose a new login here. Open "
    + "this page in the home network of the Node or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  invalidCode: "This link is wrong, expired or already used. Ask the operator of the Node for a new one.",
  invalidPassword: "The password needs 12 to 256 characters.",
  authenticatorExpired: "This took too long. Go back, continue again and scan the new code. You can delete the old "
    + "entry in your authenticator app.",
  wrongAuthenticatorCode: "The code of the authenticator app is wrong or too old. Enter the newest one. "
    + "If it keeps failing, check the clock of your phone.",
};

// The code is behind the "#", because browsers never send that part of an address. So it cannot end up in the log of a
// program between the browser and the Node.
const resetCode = new URLSearchParams(location.hash.slice(1)).get("code") ?? "";

let ticket = null;
let hasUnsavedCodes = false;

onSubmit("step-password", async () =>
{
  if (passwordOf("password") !== passwordOf("password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  const prepared = await ask("authenticator", { resetCode });
  if (prepared)
  {
    ticket = prepared.ticket;
    showAuthenticator(prepared.authenticator);
    showStep("step-authenticator");
  }
});

onSubmit("step-authenticator", async () =>
{
  const completed = await ask("complete",
  {
    resetCode,
    password: passwordOf("password"),
    ticket,
    authenticatorCode: valueOf("authenticator-code"),
  });

  if (completed)
  {
    clearPasswords();
    hasUnsavedCodes = true;
    showBackupCodes(completed.backupCodes);
    showStep("step-save");
  }
});

onSubmit("step-save", async () =>
{
  hasUnsavedCodes = false;
  showStep("");
  byId("finished").hidden = false;
});

// Leaving the page now would lose the backup codes.
window.addEventListener("beforeunload", (event) =>
{
  if (hasUnsavedCodes)
  {
    event.preventDefault();
  }
});

// Another link opened in the same tab only changes the part behind the "#", which does not reload the page.
window.addEventListener("hashchange", () => location.reload());

async function start()
{
  const state = await ask("start", { resetCode });
  if (!state)
  {
    return;
  }

  byId("node-name").textContent = state.nodeName;
  byId("shown-username").textContent = state.username;
  byId("username").value = state.username;
  byId("unencrypted").hidden = state.isEncrypted;
  showStep("step-password");
}

start();
