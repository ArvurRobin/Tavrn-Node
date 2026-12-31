"use strict";

// Leads through the first setup of a Node. Nothing is stored in the browser, and passwords are sent only once, with
// the last step.

const errorTexts =
{
  alreadyDone: "This Node is already set up.",
  httpsNeeded: "You are connected over the internet without encryption, so the setup is closed here. Open this page "
    + "on the machine itself, in your home network or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  wrongSetupCode: "This is not the current setup code. The Node makes a new one each time it starts.",
  invalidNodeName: "The name of the Node needs 1 to 64 characters.",
  invalidUsername: "The username needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  invalidPassword: "The password needs 12 to 256 characters.",
  invalidRecoveryPassword: "The password for the recovery file needs 12 to 256 characters.",
  invalidLegalInformation: "Something in the legal information is not valid. Go back and check the email address "
    + "first.",
  wrongAuthenticatorCode: "The code of the authenticator app is wrong or too old. Enter the newest one. "
    + "If it keeps failing, compare the clocks of the phone and this machine.",
};
const unreachableText = "The Node does not answer. Is it still running?";
const differentPasswordsText = "The two passwords are different.";

const steps = document.querySelectorAll("form");
let completed = null;

function byId(id)
{
  return document.getElementById(id);
}

function valueOf(id)
{
  return byId(id).value;
}

/** Systems store letters such as "ä" in different ways. This makes the same password the same everywhere. */
function passwordOf(id)
{
  return valueOf(id).normalize("NFC");
}

function showError(text)
{
  byId("error").textContent = text;
  byId("error").hidden = text === "";
}

function showStep(id)
{
  showError("");
  for (const step of steps)
  {
    step.hidden = step.id !== id;
  }

  byId(id).querySelector("input, textarea")?.focus();
}

/** Sends a request and returns the answer. Shows the reason and returns null if the Node refuses. */
async function ask(path, request)
{
  const options = request === undefined
    ? {}
    : { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(request) };

  try
  {
    const response = await fetch("/setup/api/" + path, options);
    const answer = response.status === 204 ? {} : await response.json();
    if (response.ok)
    {
      return answer;
    }

    showError(errorTexts[answer.error] ?? errorTexts.invalidRequest);
  }
  catch
  {
    showError(unreachableText);
  }

  return null;
}

/** Runs when a step is sent. The button is off meanwhile, so nothing is sent twice. */
function onSubmit(stepId, action)
{
  const step = byId(stepId);
  step.addEventListener("submit", async (event) =>
  {
    event.preventDefault();
    showError("");
    const button = step.querySelector("button:not([type])");
    button.disabled = true;
    try
    {
      await action();
    }
    finally
    {
      button.disabled = false;
    }
  });
}

function saveAsFile(name, type, content)
{
  const link = document.createElement("a");
  link.href = URL.createObjectURL(new Blob([content], { type }));
  link.download = name;
  link.click();
  URL.revokeObjectURL(link.href);
}

function showCompleted()
{
  // The passwords are not needed any more.
  for (const field of document.querySelectorAll("input[type=password]"))
  {
    field.value = "";
  }

  const items = completed.backupCodes.map((code) =>
  {
    const item = document.createElement("li");
    const text = document.createElement("code");
    text.textContent = code;
    item.append(text);
    return item;
  });
  byId("backup-codes").replaceChildren(...items);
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
    byId("qr-code").src = "data:image/svg+xml," + encodeURIComponent(prepared.qrCode);
    byId("authenticator-secret").textContent = prepared.secret.match(/.{1,4}/g).join(" ");
    byId("authenticator-code").value = "";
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
onSubmit("step-legal", async () => showStep("step-recovery"));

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

byId("save-backup-codes").addEventListener("click", () =>
{
  saveAsFile("tavrn-backup-codes.txt", "text/plain", completed.backupCodes.join("\r\n") + "\r\n");
});

for (const button of document.querySelectorAll("button[data-back]"))
{
  button.addEventListener("click", () => showStep(button.dataset.back));
}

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
