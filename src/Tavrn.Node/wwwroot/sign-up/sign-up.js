"use strict";

// Leads people to an account. Nothing is stored in the browser, and the password is sent only once, with the last
// step. The file steps.js must be loaded first.

const apiPath = "/sign-up/api/";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so you cannot sign up here. Open this page in "
    + "the home network of the Node or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  inviteNeeded: "This Node only accepts people with an invitation. Ask its operator for a link.",
  invalidInvite: "This invitation is wrong, expired or already used. Ask the operator of the Node for a new one.",
  invalidUsername: "The username needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  usernameTaken: "This username is already taken. Choose another one in the first step.",
  invalidPassword: "The password needs 12 to 256 characters.",
  ageNotConfirmed: "Please confirm your age.",
  rulesNotAccepted: "Please accept the rules.",
  authenticatorExpired: "This took too long. Go back, continue again and scan the new code. You can delete the old "
    + "entry in your authenticator app.",
  wrongAuthenticatorCode: "The code of the authenticator app is wrong or too old. Enter the newest one. "
    + "If it keeps failing, check the clock of your phone.",
  tooManyTries: "Too many people have signed up from your network. Please try again in an hour.",
};

// The invitation is behind the "#", because browsers never send that part of an address. So it cannot end up in the log
// of a program between the browser and the Node.
const inviteCode = new URLSearchParams(location.hash.slice(1)).get("invite") ?? "";

let prepared = null;
let completed = null;

onSubmit("step-account", async () =>
{
  if (passwordOf("password") !== passwordOf("password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  prepared = await ask("authenticator", { inviteCode, username: valueOf("username") });
  if (prepared)
  {
    showAuthenticator(prepared.authenticator);
    showStep("step-authenticator");
  }
});

onSubmit("step-authenticator", async () =>
{
  completed = await ask("complete",
  {
    inviteCode,
    username: valueOf("username"),
    password: passwordOf("password"),
    confirmsAge: byId("confirms-age").checked,
    acceptsRules: byId("accepts-rules").checked,
    acceptsServerRules: byId("accepts-server-rules").checked,
    ticket: prepared.ticket,
    authenticatorCode: valueOf("authenticator-code"),
  });

  if (completed)
  {
    clearPasswords();
    showBackupCodes(completed.backupCodes);
    showStep("step-save");
  }
});

onSubmit("step-save", async () =>
{
  byId("finished-text").textContent = completed.isWaiting
    ? "The operator of the Node now has to approve your account. You can use it after that."
    : "Your account is ready. You can log in now.";
  completed = null;
  showStep("");
  byId("finished").hidden = false;
});

// Leaving the page now would lose the backup codes.
window.addEventListener("beforeunload", (event) =>
{
  if (completed)
  {
    event.preventDefault();
  }
});

// Another invitation opened in the same tab only changes the part behind the "#", which does not reload the page.
window.addEventListener("hashchange", () => location.reload());

/** Shows to which Server the invitation leads, if it leads to one. */
function showServer(server)
{
  if (!server)
  {
    return;
  }

  byId("server").hidden = false;
  byId("server-text").textContent = server.isJoined
    ? `You are invited to the Server ${server.displayName}. Your new account joins it at once.`
    : `You are invited to the Server ${server.displayName}. Keep the invitation, and enter it in the app once you can `
      + "log in.";
  const mustAccept = server.isJoined && server.rules !== "";
  byId("server-rules-box").hidden = !mustAccept;
  byId("server-rules").textContent = server.rules;
  byId("accepts-server-rules").required = mustAccept;
}

async function start()
{
  const state = await ask("start", { inviteCode });
  if (!state)
  {
    return;
  }

  byId("node-name").textContent = state.nodeName;
  byId("minimum-age").textContent = state.minimumAge;
  byId("rules").hidden = !state.hasRules;
  byId("accepts-rules").required = state.hasRules;
  byId("needs-approval").hidden = !state.needsApproval;
  showServer(state.server);
  byId("unencrypted").hidden = state.isEncrypted;
  if (state.username)
  {
    byId("username").value = state.username;
    byId("username").readOnly = true;
    byId("username-hint").textContent = "The operator of the Node has chosen this name for you.";
  }

  showStep("step-account");
}

start();
