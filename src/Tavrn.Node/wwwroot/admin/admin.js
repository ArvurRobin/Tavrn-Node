"use strict";

// What Node Admins manage in the browser. The file steps.js must be loaded first.

const apiPath = "/api/admin";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so this page is closed here. Open it in the "
    + "home network of the Node or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  notAllowed: "Only Node Admins can use this page.",
  notFound: "This entry does not exist any more. Please reload the page.",
  invalidUsername: "The username needs 3 to 32 characters: A to Z, digits, hyphen and underscore.",
  usernameTaken: "This username is already taken.",
  invalidSignUpSettings: "The minimum age must be between 1 and 99 years.",
  invalidLegalInformation: "Something in the legal information is not valid. Check the email address first.",
  legalInformationIncomplete: "Open sign-up needs complete legal information: name, address, email and rules.",
  invalidConnectionLimit: "The number must be between 10 and 1000.",
};

/** Makes a change, then shows the lists as they are now. */
async function change(path, request, notice)
{
  if (await ask(path, request))
  {
    await refreshLists();
    showNotice(notice);
  }
}

function showAccounts(accounts)
{
  const items = accounts.map(({ accountId, username, createdAt }) => createElement("li",
    createElement("strong", username), `, signed up on ${showDate(createdAt)}`, createElement("br"),
    createButton("Approve", () => change("/accounts/approve", { accountId }, `${username} can log in now.`)),
    createButton("Refuse and delete", () => change("/accounts/refuse", { accountId }, `${username} is deleted.`))));
  byId("accounts").replaceChildren(...items);
  byId("no-accounts").hidden = accounts.length > 0;
}

function showInvites(invites)
{
  const items = invites.map(({ id, username, expiresAt }) => createElement("li",
    username ? createElement("strong", username) : "Without a username", `, works until ${showDate(expiresAt)}`,
    createElement("br"),
    createButton("Cancel", () => change("/invites/cancel", { id }, "The invitation does not work any more."))));
  byId("invites").replaceChildren(...items);
  byId("no-invites").hidden = invites.length > 0;
}

async function refreshLists()
{
  const state = await ask("");
  if (state)
  {
    showAccounts(state.waitingAccounts);
    showInvites(state.invites);
  }

  return state;
}

onSubmit("create-invite", async () =>
{
  const created = await ask("/invites", { username: valueOf("invite-username") });
  if (created)
  {
    // Behind the "#", because browsers never send that part of an address.
    byId("invite-link").textContent = `${location.origin}/sign-up/#invite=${created.code}`;
    byId("new-invite").hidden = false;
    byId("invite-username").value = "";
    await refreshLists();
  }
});

async function copyInvite()
{
  try
  {
    await navigator.clipboard.writeText(byId("invite-link").textContent);
    showNotice("The link is copied.");
  }
  catch
  {
    // Browsers allow it only over HTTPS or on the same machine.
    getSelection().selectAllChildren(byId("invite-link"));
    showNotice("The link is selected. Copy it with Ctrl+C.");
  }
}

/** Only open sign-up can need approval. */
function showApproval()
{
  byId("approval").hidden = document.querySelector("input[name=sign-up-mode]:checked").value !== "open";
}

for (const choice of document.querySelectorAll("input[name=sign-up-mode]"))
{
  choice.addEventListener("change", showApproval);
}

onSubmit("sign-up", () =>
{
  const mode = document.querySelector("input[name=sign-up-mode]:checked").value;
  return change("/sign-up",
  {
    mode,
    needsApproval: mode === "open" && byId("needs-approval").checked,
    minimumAge: Number(valueOf("minimum-age")),
  }, "The choices about new accounts are saved.");
});

onSubmit("legal", () => change("/legal",
{
  operatorName: valueOf("operator-name"),
  postalAddress: valueOf("postal-address"),
  email: valueOf("email"),
  morePrivacy: valueOf("more-privacy"),
  rules: valueOf("rules"),
}, "The legal information is saved."));

onSubmit("connections", () => change("/connections",
{
  connectionsPerAddress: Number(valueOf("connections-per-address")),
}, "The number of connections is saved."));

async function start()
{
  const state = await refreshLists();
  if (!state)
  {
    return;
  }

  document.querySelector(`input[name=sign-up-mode][value=${state.signUp.mode}]`).checked = true;
  byId("needs-approval").checked = state.signUp.needsApproval;
  byId("minimum-age").value = state.signUp.minimumAge;
  byId("operator-name").value = state.legal.operatorName;
  byId("postal-address").value = state.legal.postalAddress;
  byId("email").value = state.legal.email;
  byId("rules").value = state.legal.rules;
  byId("more-privacy").value = state.legal.morePrivacy;
  byId("connections-per-address").value = state.connectionsPerAddress;
  showApproval();
  byId("administration").hidden = false;
}

byId("copy-invite").append(createButton("Copy link", copyInvite));
start();
