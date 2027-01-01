"use strict";

// Leads through the first setup of a Node. Nothing is stored in the browser, and passwords are sent only once, with
// the last step. The file steps.js must be loaded first.

const apiPath = "/setup/api/";
const errorTexts =
{
  alreadyDone: "This Node is already set up.",
  httpsNeeded: "You are connected over the internet without encryption, so the setup is closed here. Open this page "
    + "on the machine itself, in your home network or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  wrongSetupCode: "This is not the current setup code. The Node makes a new one each time it starts.",
  invalidNodeName: "The name of the Node needs 1 to 64 characters.",
  invalidServerName: "The name of the Server needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  invalidUsername: "The username needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  invalidPassword: "The password needs 12 to 256 characters.",
  invalidRecoveryPassword: "The password for the recovery file needs 12 to 256 characters.",
  invalidSignUpSettings: "The minimum age must be between 1 and 99 years.",
  legalInformationIncomplete: "Open sign-up needs complete legal information: name, address, email and rules. Go back "
    + "and fill in what is missing, or choose another way to sign up.",
  invalidLegalInformation: "Something in the legal information is not valid. Go back and check the email address "
    + "first.",
  wrongAuthenticatorCode: "The code of the authenticator app is wrong or too old. Enter the newest one. "
    + "If it keeps failing, compare the clocks of the phone and this machine.",
};

let completed = null;

function showCompleted()
{
  clearPasswords();
  showBackupCodes(completed.backupCodes);
  showStep("step-save");
}

onSubmit("step-code", async () =>
{
  if (await ask("check-code", { setupCode: valueOf("setup-code") }))
  {
    showStep("step-account");
  }
});

onSubmit("step-account", async () =>
{
  if (passwordOf("password") !== passwordOf("password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  const prepared = await ask("authenticator",
  {
    setupCode: valueOf("setup-code"),
    nodeName: valueOf("node-name"),
    username: valueOf("username"),
  });

  if (prepared)
  {
    showAuthenticator(prepared);
    showStep("step-authenticator");
  }
});

onSubmit("step-authenticator", async () =>
{
  const confirmed = await ask("confirm-authenticator",
  {
    setupCode: valueOf("setup-code"),
    authenticatorCode: valueOf("authenticator-code"),
  });

  if (confirmed)
  {
    showStep("step-legal");
  }
});

// The browser has already checked the fields, and the Node checks them again with the last step.
onSubmit("step-legal", async () =>
{
  const isComplete = ["operator-name", "postal-address", "email", "rules"].every((id) => valueOf(id).trim() !== "");
  byId("mode-open").disabled = !isComplete;
  byId("open-unavailable").hidden = isComplete;
  if (!isComplete && byId("mode-open").checked)
  {
    byId("mode-invite-only").checked = true;
  }

  showApproval();
  showStep("step-sign-up");
});

/** Only open sign-up can need approval. */
function showApproval()
{
  byId("approval").hidden = !byId("mode-open").checked;
}

for (const choice of document.querySelectorAll("input[name=sign-up-mode]"))
{
  choice.addEventListener("change", showApproval);
}

onSubmit("step-sign-up", async () => showStep("step-recovery"));

onSubmit("step-recovery", async () =>
{
  if (passwordOf("recovery-password") !== passwordOf("recovery-password-again"))
  {
    showError(differentPasswordsText);
    return;
  }

  completed = await ask("complete",
  {
    setupCode: valueOf("setup-code"),
    nodeName: valueOf("node-name"),
    serverName: valueOf("server-name").trim(),
    username: valueOf("username"),
    password: passwordOf("password"),
    recoveryPassword: passwordOf("recovery-password"),
    legal:
    {
      operatorName: valueOf("operator-name"),
      postalAddress: valueOf("postal-address"),
      email: valueOf("email"),
      morePrivacy: valueOf("more-privacy"),
      rules: valueOf("rules"),
    },
    signUp:
    {
      mode: document.querySelector("input[name=sign-up-mode]:checked").value,
      needsApproval: byId("mode-open").checked && byId("needs-approval").checked,
      minimumAge: Number(valueOf("minimum-age")),
    },
  });

  if (completed)
  {
    showCompleted();
  }
});

onSubmit("step-save", async () =>
{
  completed = null;
  location.replace("/");
});

byId("save-recovery-file").addEventListener("click", () =>
{
  saveAsFile("tavrn-node-recovery.json", "application/json", completed.recoveryFile);
});

// Leaving the page now would lose the recovery file and the backup codes.
window.addEventListener("beforeunload", (event) =>
{
  if (completed)
  {
    event.preventDefault();
  }
});

async function start()
{
  const state = await ask("state");
  if (state)
  {
    byId("unencrypted").hidden = state.isEncrypted;
    showStep("step-code");
  }
}

start();
