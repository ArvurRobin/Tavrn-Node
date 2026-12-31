"use strict";

// Shared by the pages that lead through several steps: the setup and the sign-up. Each step is a form, and only one
// is visible. The script of the page names the address of its requests in "apiPath", and the sentence for each error
// in "errorTexts".

const unreachableText = "The Node does not answer. Is it still running?";
const differentPasswordsText = "The two passwords are different.";

const steps = document.querySelectorAll("form");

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

/** Shows only this step, or none if there is no step with that name. */
function showStep(id)
{
  showError("");
  for (const step of steps)
  {
    step.hidden = step.id !== id;
  }

  byId(id)?.querySelector("input, textarea")?.focus();
}

/** Sends a request and returns the answer. Shows the reason and returns null if the Node refuses. */
async function ask(path, request)
{
  const options = request === undefined
    ? {}
    : { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(request) };

  try
  {
    const response = await fetch(apiPath + path, options);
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

/** The passwords are not needed any more once everything is done. */
function clearPasswords()
{
  for (const field of document.querySelectorAll("input[type=password]"))
  {
    field.value = "";
  }
}

function showAuthenticator(prepared)
{
  byId("qr-code").src = "data:image/svg+xml," + encodeURIComponent(prepared.qrCode);
  byId("authenticator-secret").textContent = prepared.secret.match(/.{1,4}/g).join(" ");
  byId("authenticator-code").value = "";
}

function showBackupCodes(codes)
{
  const items = codes.map((code) =>
  {
    const item = document.createElement("li");
    const text = document.createElement("code");
    text.textContent = code;
    item.append(text);
    return item;
  });
  byId("backup-codes").replaceChildren(...items);
  byId("save-backup-codes").onclick = () =>
    saveAsFile("tavrn-backup-codes.txt", "text/plain", codes.join("\r\n") + "\r\n");
}

for (const button of document.querySelectorAll("button[data-back]"))
{
  button.addEventListener("click", () => showStep(button.dataset.back));
}
