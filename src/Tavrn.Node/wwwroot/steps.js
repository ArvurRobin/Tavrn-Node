"use strict";

// Shared by all pages that send something to the Node. Some lead through several steps, such as the setup and the
// sign-up: each step is a form, and only one is visible. The script of the page names the address of its requests in
// "apiPath", and the sentence for each error in "errorTexts".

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
  if (text !== "")
  {
    byId("error").scrollIntoView({ block: "nearest" });
  }
}

function describeWait(seconds)
{
  const minutes = Math.ceil(seconds / 60);
  return seconds <= 60 ? `${seconds} seconds` : `${minutes} minutes`;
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

/**
 * Sends a request and returns the answer. If the Node refuses, it returns null and shows the reason, unless there is a
 * function for this error among the reactions. The last function says what to read from the answer.
 */
async function ask(path, request, reactions = {}, read = (response) => response.json())
{
  const options = request === undefined
    ? {}
    : { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(request) };

  try
  {
    const response = await fetch(apiPath + path, options);
    if (response.ok)
    {
      return response.status === 204 ? {} : await read(response);
    }

    const answer = await response.json();
    if (answer.error === "notLoggedIn")
    {
      location.replace("/login/");
      return null;
    }

    if (reactions[answer.error])
    {
      reactions[answer.error](answer);
      return null;
    }

    const text = errorTexts[answer.error] ?? errorTexts.invalidRequest;
    showError(text
      .replace("{wait}", () => describeWait(answer.waitSeconds))
      .replace("{reason}", () => answer.reason));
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
    if (byId("notice"))
    {
      byId("notice").hidden = true;
    }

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
  saveBlob(name, new Blob([content], { type }));
}

function saveBlob(name, blob)
{
  const link = document.createElement("a");
  link.href = URL.createObjectURL(blob);
  link.download = name;
  link.click();
  URL.revokeObjectURL(link.href);
}

/** Sends a request whose answer is a file, and saves that. Returns null if the Node refuses. */
async function askForFile(path, request, name)
{
  const blob = await ask(path, request, {}, (response) => response.blob());
  if (blob)
  {
    saveBlob(name, blob);
  }

  return blob;
}

/** The passwords are not needed any more once everything is done. */
function clearPasswords()
{
  for (const field of document.querySelectorAll("input[type=password]"))
  {
    field.value = "";
  }
}

/** Opens a dialog of the page with one field, and returns what was entered. Returns null if the person cancels. */
function askInDialog(dialogId, fieldId)
{
  const dialog = byId(dialogId);
  byId(fieldId).value = "";
  dialog.returnValue = "";
  dialog.showModal();
  return new Promise((resolve) =>
  {
    dialog.addEventListener(
      "close",
      () => resolve(dialog.returnValue === "confirmed" ? valueOf(fieldId) : null),
      { once: true });
  });
}

/** Asks for the second factor before a sensitive change. The text says what the change does, if that is not clear. */
function askForCode(text = "")
{
  byId("confirm-text").textContent = text;
  return askInDialog("confirm", "confirm-code");
}

function showNotice(text)
{
  byId("notice").textContent = text;
  byId("notice").hidden = false;
  byId("notice").scrollIntoView({ block: "nearest" });
}

/** Dates are enough here, and shown the way the visitor's system does. */
function showDate(milliseconds)
{
  return new Date(milliseconds).toLocaleDateString();
}

/** Builds a table row or list entry. Text from other people is only ever added as text, never as HTML. */
function createElement(name, ...content)
{
  const element = document.createElement(name);
  element.append(...content);
  return element;
}

/** Fills a list, and shows another element while the list is empty. */
function showList(listId, emptyId, items)
{
  byId(listId).replaceChildren(...items);
  byId(emptyId).hidden = items.length > 0;
}

function createButton(text, action)
{
  const button = createElement("button", text);
  button.type = "button";
  button.className = "secondary";
  button.addEventListener("click", async () =>
  {
    showError("");
    byId("notice").hidden = true;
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
  return button;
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
