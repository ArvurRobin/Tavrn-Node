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
  invalidInactivity: "The number must be between 6 and 120 months.",
  invalidEmail: "This is not a valid email address.",
  invalidMailSettings: "Something in the mail settings is not valid. Without encryption, the mail server must be on "
    + "this machine. The address of the Node must look like https://example.org.",
  mailPasswordNeeded: "Enter the password too. The saved one only works with the mail server and username it was saved "
    + "with.",
  invalidServerCreation: "The number of Servers must be between 1 and 1000.",
  invalidServerLimit: "These numbers do not fit together. The default must lie between the lowest and the highest.",
  notAMember: "There is no such member. The new Owner has to join the Server first.",
  invalidReason: "Please enter a reason with up to 500 characters.",
  ownAccount: "You cannot do this to your own account.",
  wrongCode: "The code is wrong or was used before. Each one works only once, so wait for the next one.",
  tooManyTries: "There were too many wrong codes. Please try again in {wait}.",
  invalidBackupSettings: "Something in the settings for backups is not valid. The folder must be a complete path, such "
    + "as /mnt/backups.",
  backupFolderUnusable: "The Node cannot write into this folder. How to allow it is described in the instructions for "
    + "installing the Node.",
  backupRunning: "A backup is being made already.",
  invalidRecoveryPassword: "The password needs 12 to 256 characters.",
  invalidUpdateSettings: "The hour must be between 0 and 23.",
  noUpdate: "This version cannot be installed any more. Please reload the page.",
  tooManyExports: "Other downloads are running at the moment. Please try again in a few minutes.",
};

const mailProblems =
{
  notSetUp: "No mail server is set up.",
  unreachable: "The mail server does not answer. Check its name and port.",
  notEncrypted: "The connection to the mail server could not be encrypted. Check the encryption, the port and the "
    + "name.",
  loginRefused: "The mail server does not accept the username and password.",
  refused: "The mail server refused the email. Check the sender and the recipient.",
};

/** Makes a change, then shows the lists as they are now. */
async function change(path, request, notice)
{
  if (await ask(path, request))
  {
    await refresh();
    showNotice(notice);
  }
}

function showWaiting(accounts)
{
  showList("accounts", "no-accounts", accounts.map(({ accountId, username, createdAt }) => createElement("li",
    createElement("strong", username), `, signed up on ${showDate(createdAt)}`, createElement("br"),
    createButton("Approve", () => change("/accounts/approve", { accountId }, `${username} can log in now.`)),
    createButton("Refuse and delete", () => change("/accounts/refuse", { accountId }, `${username} is deleted.`)))));
}

function describeAccount(account)
{
  const parts = [`since ${showDate(account.createdAt)}`];
  if (account.isNodeAdmin)
  {
    parts.push("Node Admin");
  }

  if (!account.hasLogin)
  {
    parts.push("has to choose a new login with the link");
  }

  return parts.join(", ");
}

function showFoundAccount(account)
{
  const { accountId, username } = account;
  const item = createElement("li", createElement("strong", username), createElement("br"), describeAccount(account));
  if (account.suspendedAt)
  {
    item.append(createElement("br"), `Suspended on ${showDate(account.suspendedAt)}: ${account.suspensionReason}`);
  }

  if (account.deletedAt)
  {
    item.append(createElement("br"), `Deleted on ${showDate(account.deletedAt)}. Only restore it if the owner asks you `
      + "to.");
    item.append(createElement("br"), createButton("Restore", () =>
      change("/accounts/restore", { accountId }, `The account of ${username} is restored.`)));
  }
  else
  {
    item.append(createElement("br"), createButton("Reset login", () => resetLogin(account)));
  }

  if (account.suspendedAt)
  {
    item.append(createButton("Download data", () => exportData(account)));
  }

  item.append(account.suspendedAt
    ? createButton("Lift suspension", () =>
      change("/accounts/lift-suspension", { accountId }, `${username} can log in again.`))
    : createButton("Suspend", () => suspend(account)));
  return item;
}

async function searchAccounts()
{
  const found = await ask(`/accounts?name=${encodeURIComponent(valueOf("account-name").trim())}`);
  if (found)
  {
    showList("found-accounts", "no-found-accounts", found.accounts.map(showFoundAccount));
    byId("more-accounts").hidden = !found.hasMore;
  }
}

async function suspend({ accountId, username })
{
  byId("suspend-username").textContent = username;
  const reason = await askInDialog("suspend", "suspend-reason");
  if (reason !== null)
  {
    await change("/accounts/suspend", { accountId, reason }, `${username} is suspended.`);
  }
}

/** Whoever is suspended still has the right to get their data, but cannot log in to do so. */
async function exportData({ accountId, username })
{
  const code = await askForCode(`The file contains everything that this Node stores about ${username}, also their `
    + "messages. Only do this if they have asked for it, and send it only to them. The log will show it.");
  if (code !== null && await askForFile("/accounts/export", { accountId, code }, `tavrn-data-${accountId}.zip`))
  {
    await refresh();
    showNotice(`The data of ${username} is saved as a file.`);
  }
}

onSubmit("delete-messages", async () =>
{
  const accountId = Number(valueOf("deleted-account-id"));
  const code = await askForCode(`All messages of the deleted account ${accountId} disappear for good.`);
  if (code !== null && await ask("/accounts/delete-messages", { accountId, code }))
  {
    byId("deleted-account-id").value = "";
    await refresh();
    showNotice("The messages are hidden now, and are deleted within minutes.");
  }
});

async function resetLogin({ accountId, username, hasEmail })
{
  const code = await askForCode(`The password, the authenticator app and the backup codes of ${username} stop working `
    + "at once, and all devices are logged out. The person then chooses a new login with a link.");
  if (code === null)
  {
    return;
  }

  const link = await ask("/accounts/reset", { accountId, code });
  if (link)
  {
    await refresh();
    byId("reset-username").textContent = username;
    showLink("reset-link", `/reset/#code=${link.code}`, link, hasEmail);
  }
}

/** Shows a new link, unless the Node has sent it by email. */
function showLink(id, path, { code, mail }, hasEmail)
{
  byId(id).textContent = location.origin + path;
  byId(id).closest(".box").hidden = code === null;
  if (code === null)
  {
    showNotice("The link was sent by email.");
  }
  else if (hasEmail)
  {
    showError(`The email was not sent, so please send the link yourself. ${mailProblems[mail]}`);
  }
}

function showInvites(invites)
{
  showList("invites", "no-invites", invites.map(({ id, username, email, expiresAt }) => createElement("li",
    username ? createElement("strong", username) : "Without a username", email ? `, for ${email}` : "",
    `, works until ${showDate(expiresAt)}`, createElement("br"),
    createButton("Cancel", () => change("/invites/cancel", { id }, "The invitation does not work any more.")))));
}

function showMailUse(mail)
{
  byId("mail-in-use").hidden = !mail;
  byId("invite-by-email").hidden = !mail;
}

/** Shows everything that changes through the buttons of this page. What is in the forms stays. */
async function refresh()
{
  const state = await ask("");
  if (state)
  {
    showWaiting(state.waitingAccounts);
    byId("disk-full").hidden = !state.isDiskNearlyFull;
    showInvites(state.invites);
    showMailUse(state.mail);
    await searchAccounts();
    await refreshReports();
    await refreshServers();
    await refreshBackups();
    await refreshUpdates();
  }

  return state;
}

onSubmit("search-accounts", searchAccounts);

onSubmit("create-invite", async () =>
{
  // The field keeps its text while it is hidden.
  const email = byId("invite-by-email").hidden ? "" : valueOf("invite-email").trim();
  const link = await ask("/invites", { username: valueOf("invite-username"), email });
  if (link)
  {
    byId("invite-username").value = "";
    byId("invite-email").value = "";
    await refresh();

    // Behind the "#", because browsers never send that part of an address.
    showLink("invite-link", `/sign-up/#invite=${link.code}`, link, email !== "");
  }
});

async function copyLink(id)
{
  try
  {
    await navigator.clipboard.writeText(byId(id).textContent);
    showNotice("The link is copied.");
  }
  catch
  {
    // Browsers allow it only over HTTPS or on the same machine.
    getSelection().selectAllChildren(byId(id));
    showNotice("The link is selected. Copy it with Ctrl+C.");
  }
}

/** Only open sign-up can need approval, and if you create every account, invitations to Servers cannot do it. */
function showApproval()
{
  const mode = document.querySelector("input[name=sign-up-mode]:checked").value;
  byId("approval").hidden = mode !== "open";
  byId("server-invites").hidden = mode === "adminCreated";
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
    allowsServerInvites: mode !== "adminCreated" && byId("allows-server-invites").checked,
  }, "The choices about new accounts are saved.");
});

const mailPorts = { tls: 465, startTls: 587, none: 25 };

byId("mail-encryption").addEventListener("change", () =>
{
  byId("mail-port").value = mailPorts[valueOf("mail-encryption")];
});

onSubmit("mail", async () =>
{
  const code = await askForCode();
  if (code === null)
  {
    return;
  }

  const settings =
  {
    host: valueOf("mail-host"),
    port: Number(valueOf("mail-port")),
    encryption: valueOf("mail-encryption"),
    username: valueOf("mail-username"),
    sender: valueOf("mail-sender"),
    nodeAddress: valueOf("node-address"),
  };
  if (await ask("/mail", { settings, password: valueOf("mail-password"), code }))
  {
    clearPasswords();
    await refresh();
    showNotice("The mail settings are saved. Send a test email now.");
  }
});

onSubmit("test-mail", async () =>
{
  const tested = await ask("/mail/test", { recipient: valueOf("test-recipient").trim() });
  if (tested?.result === "sent")
  {
    showNotice("The mail server has accepted the test email. Check whether it arrives.");
  }
  else if (tested)
  {
    showError(mailProblems[tested.result]);
  }
});

async function removeMail()
{
  if (await ask("/mail/remove", {}))
  {
    showMailSettings(null);
    await refresh();
    showNotice("The Node sends no emails any more, and the password is deleted.");
  }
}

function showMailSettings(mail)
{
  byId("mail-host").value = mail?.host ?? "";
  byId("mail-encryption").value = mail?.encryption ?? "tls";
  byId("mail-port").value = mail?.port ?? mailPorts.tls;
  byId("mail-username").value = mail?.username ?? "";
  byId("mail-sender").value = mail?.sender ?? "";
  byId("node-address").value = mail?.nodeAddress ?? location.origin;
}

onSubmit("legal", () => change("/legal",
{
  operatorName: valueOf("operator-name"),
  postalAddress: valueOf("postal-address"),
  email: valueOf("email"),
  morePrivacy: valueOf("more-privacy"),
  rules: valueOf("rules"),
}, "The legal information is saved."));

onSubmit("inactivity", () => change("/inactivity",
{
  months: Number(valueOf("inactive-months")),
}, "The number of months is saved."));

onSubmit("connections", () => change("/connections",
{
  connectionsPerAddress: Number(valueOf("connections-per-address")),
}, "The number of connections is saved."));

async function start()
{
  const state = await refresh();
  if (!state)
  {
    return;
  }

  document.querySelector(`input[name=sign-up-mode][value=${state.signUp.mode}]`).checked = true;
  byId("needs-approval").checked = state.signUp.needsApproval;
  byId("minimum-age").value = state.signUp.minimumAge;
  byId("allows-server-invites").checked = state.signUp.allowsServerInvites;
  byId("operator-name").value = state.legal.operatorName;
  byId("postal-address").value = state.legal.postalAddress;
  byId("email").value = state.legal.email;
  byId("rules").value = state.legal.rules;
  byId("more-privacy").value = state.legal.morePrivacy;
  byId("connections-per-address").value = state.connectionsPerAddress;
  byId("inactive-months").value = state.inactiveMonths;
  showMailSettings(state.mail);
  showApproval();
  await showServerSettings();
  await showBackupSettings();
  await showUpdateSettings();
  byId("administration").hidden = false;
}

byId("copy-invite").append(createButton("Copy link", () => copyLink("invite-link")));
byId("copy-reset").append(createButton("Copy link", () => copyLink("reset-link")));
byId("remove-mail").append(createButton("Stop sending emails", removeMail));
start();
