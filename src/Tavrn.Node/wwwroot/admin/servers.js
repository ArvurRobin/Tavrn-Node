"use strict";

// The part of the page for Node Admins that is about Servers and the log. The files steps.js and admin.js are needed as
// well.

const noLimit = 2147483647;

// The numbers of ServerSetting in server.proto.
const settingNames =
{
  1: "Messages that a Server can receive at once",
  2: "Messages per second after that",
  3: "Storage in MB",
  4: "Size of a file in MB",
  5: "People in voice channels",
  6: "Days for which the log of a Server is kept",
  7: "Characters in a message (10000 at most)",
  8: "Pinned messages in each channel and post, and pinned posts in each forum",
};

const actionNames =
{
  ServerHandedOver: "New Owner for",
  ServerDeleted: "Deleted the Server",
  ServerRestored: "Restored the Server",
  ServerSuspended: "Suspended the Server",
  ServerSuspensionLifted: "Lifted the suspension of the Server",
  ServerLimitChanged: "Changed a limit of",
  AccountInvited: "Invited someone to the Node",
  AccountInviteCancelled: "Cancelled an invitation to the Node",
  AccountApproved: "Approved the account",
  AccountRefused: "Refused an account",
  AccountSuspended: "Suspended the account",
  AccountSuspensionLifted: "Lifted the suspension of the account",
  AccountLoginReset: "Reset the login of",
  AccountRestored: "Restored the account",
  ServerCreatorAdded: "Allowed to create Servers:",
  ServerCreatorRemoved: "No longer allowed to create Servers:",
  NodeSettingsChanged: "Changed settings:",
  RecoveryCommandUsed: "Recovery command used on the machine of the Node for",
  AccountDataExported: "Downloaded the data of",
  AccountMessagesDeleted: "Deleted the messages of",
  RecoveryFileCreated: "Created a new recovery file",
  BackupStarted: "Started a backup",
  UpdateStarted: "Started the update to version",
  MessageDeleted: "Deleted a message of",
  ReportDecided: "Decided a report",
};

function describeValue(value)
{
  return value === noLimit ? "no limit" : String(value);
}

function describeStorage(bytes)
{
  return bytes === 0 ? "no files" : `${Math.ceil(bytes / 1024 / 1024)} MB of files`;
}

/** An empty field stands for "no limit". */
function readValue(text)
{
  return text.trim() === "" ? noLimit : Number(text);
}

/** Asks for the reason of an action, and for one more value if there is a label for it. Returns null on cancel. */
async function askAboutServer(title, text, label = "", value = "")
{
  byId("server-action-title").textContent = title;
  byId("server-action-text").textContent = text;
  byId("server-action-label").textContent = label;
  byId("server-action-more").hidden = label === "";
  byId("server-action-value").value = value;
  const reason = await askInDialog("server-action", "server-action-reason");
  return reason === null ? null : { reason, value: valueOf("server-action-value").trim() };
}

async function changeServer(path, serverId, title, text, notice)
{
  const answer = await askAboutServer(title, text);
  if (answer)
  {
    await change(path, { serverId, reason: answer.reason }, notice);
  }
}

async function nameOwner({ serverId, name })
{
  const answer = await askAboutServer(
    `New Owner for ${name}`,
    "The former Owner stays on the Server as an Admin.",
    "Username of a member");
  if (answer)
  {
    await change(
      "/servers/owner",
      { serverId, username: answer.value, reason: answer.reason },
      `${name} now belongs to ${answer.value}.`);
  }
}

async function changeLimit({ serverId, name, limits }, setting)
{
  const current = limits.find((limit) => limit.setting === setting);
  const answer = await askAboutServer(
    `Limit for ${name}`,
    `${settingNames[setting]}. Leave the field empty to give this Server the same limit as all others.`,
    "Highest value",
    current ? String(current.highest) : "");
  if (answer)
  {
    const highest = answer.value === "" ? null : Number(answer.value);
    await change("/servers/limit", { serverId, setting, highest, reason: answer.reason }, "The limit is saved.");
  }
}

/** Lets the Node Admin choose for which setting the Server gets its own limit. */
function createLimitChoice(server)
{
  const choice = document.createElement("select");
  choice.setAttribute("aria-label", `Own limit for ${server.name}`);
  choice.append(new Option("Own limit for this Server", ""));
  for (const [setting, name] of Object.entries(settingNames))
  {
    choice.append(new Option(name, setting));
  }

  choice.addEventListener("change", async () =>
  {
    const setting = Number(choice.value);
    choice.value = "";
    await changeLimit(server, setting);
  });
  return choice;
}

function showServer(server)
{
  const { serverId, name, displayName, members, storedBytes } = server;
  const people = members === 1 ? "1 member" : `${members} members`;
  const item = createElement("li", createElement("strong", displayName),
    name === displayName ? "" : ` (${name})`, createElement("br"),
    `Owner: ${server.owner}, ${people}, ${describeStorage(storedBytes)}, ${server.isListed ? "listed" : "hidden"}`);
  for (const { setting, highest } of server.limits)
  {
    item.append(createElement("br"), `Own limit: ${settingNames[setting]}: ${describeValue(highest)}`);
  }

  if (server.suspensionReason !== null)
  {
    item.append(createElement("br"), `Suspended: ${server.suspensionReason}`);
  }

  if (server.deletedAt !== null)
  {
    item.append(createElement("br"), `Deleted on ${showDate(server.deletedAt)}. Removed for good 30 days later.`,
      createElement("br"), createButton("Restore", () => changeServer("/servers/restore", serverId, `Restore ${name}`,
        "The Server comes back with everything on it.", `${name} is restored.`)));
    return item;
  }

  item.append(createElement("br"));
  item.append(server.suspensionReason === null
    ? createButton("Suspend", () => changeServer("/servers/suspend", serverId, `Suspend ${name}`,
      "Members still see the Server, but nobody can open it. Its Admins see the reason.", `${name} is suspended.`))
    : createButton("Lift suspension", () => changeServer("/servers/lift-suspension", serverId,
      `Lift the suspension of ${name}`, "Everyone can open the Server again.", `${name} is open again.`)));
  item.append(createButton("New Owner", () => nameOwner(server)));
  item.append(createButton("Delete", () => changeServer("/servers/delete", serverId, `Delete ${name}`,
    "The Server closes at once. For 30 days, only a Node Admin can restore it.", `${name} is deleted.`)));
  item.append(createLimitChoice(server));
  return item;
}

async function searchServers()
{
  const found = await ask(`/servers?name=${encodeURIComponent(valueOf("server-name").trim())}`);
  if (found)
  {
    showList("servers", "no-servers", found.servers.map(showServer));
    byId("more-servers").hidden = !found.hasMore;
  }
}

function showCreators(creators)
{
  showList("creators", "no-creators", creators.map(({ username }) => createElement("li",
    createElement("strong", username), createElement("br"),
    createButton("Remove", () => change("/servers/creators", { username, isAllowed: false },
      `${username} cannot create Servers any more.`)))));
}

function showLogEntry({ happenedAt, action, actor, account, subject, reason })
{
  const what = [actionNames[action] ?? action, account, subject].filter((part) => part !== "").join(" ");
  const item = createElement("li", createElement("strong", what), createElement("br"),
    `${actor || "Deleted user"}, ${new Date(happenedAt).toLocaleString()}`);
  if (reason !== "")
  {
    item.append(createElement("br"), `Reason: ${reason}`);
  }

  return item;
}

/** Shows the newest entries of the log, or adds older ones below. */
async function showLog(before = 0)
{
  const page = await ask(`/log?before=${before}`);
  if (!page)
  {
    return;
  }

  const items = page.entries.map(showLogEntry);
  if (before === 0)
  {
    showList("log", "no-log", items);
  }
  else
  {
    byId("log").append(...items);
  }

  byId("older-log").hidden = !page.hasMore;
  byId("older-log").replaceChildren(createButton("Show older entries", () => showLog(page.entries.at(-1).id)));
}

/** Shows what changes through the buttons of this page. What is in the forms stays. */
async function refreshServers()
{
  const state = await ask("/servers/settings");
  if (state)
  {
    showCreators(state.creators);
    await searchServers();
    await showLog();
  }

  return state;
}

function createNumberField(label, value, mayBeEmpty)
{
  const field = document.createElement("input");
  field.type = "number";
  field.min = 0;
  field.required = !mayBeEmpty;
  field.value = value === noLimit ? "" : value;
  field.placeholder = mayBeEmpty ? "No limit" : "";
  return { field, label: createElement("label", label, field) };
}

/** Builds the form for the default and the limits of one setting. */
function createSettingForm(rule)
{
  const isLog = rule.setting === 6;
  const canBeUnlimited = !isLog && rule.setting !== 7;
  const byDefault = createNumberField("Default", rule.default, canBeUnlimited);
  const lowest = createNumberField("Lowest", rule.lowest, false);
  const highest = createNumberField("Highest", rule.highest, canBeUnlimited);
  const form = createElement("form", createElement("h3", settingNames[rule.setting]), byDefault.label, highest.label);

  // Only the log has a shortest time that matters. Everything else is about limits upwards.
  if (isLog)
  {
    form.append(lowest.label);
  }

  form.id = `setting-${rule.setting}`;
  form.append(createElement("button", "Save"));
  return [form, () => change("/servers/settings",
  {
    setting: rule.setting,
    default: readValue(byDefault.field.value),
    lowest: readValue(lowest.field.value),
    highest: readValue(highest.field.value),
  }, "The limits are saved.")];
}

/** Fills the forms with what counts now. Runs once, so that nothing that someone is typing is lost. */
async function showServerSettings()
{
  const state = await ask("/servers/settings");
  if (!state)
  {
    return;
  }

  document.querySelector(`input[name=creation-mode][value=${state.creationMode}]`).checked = true;
  byId("servers-per-account").value = state.serversPerAccount;
  for (const rule of state.settings)
  {
    const [form, save] = createSettingForm(rule);
    byId("server-settings").append(form);
    onSubmit(form.id, save);
  }
}

onSubmit("search-servers", searchServers);

onSubmit("server-creation", () => change("/servers/creation",
{
  mode: document.querySelector("input[name=creation-mode]:checked").value,
  serversPerAccount: Number(valueOf("servers-per-account")),
}, "The choices about new Servers are saved."));

onSubmit("add-creator", async () =>
{
  const username = valueOf("creator-name").trim();
  await change("/servers/creators", { username, isAllowed: true }, `${username} can create Servers now.`);
  byId("creator-name").value = "";
});
