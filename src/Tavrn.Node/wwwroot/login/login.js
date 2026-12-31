"use strict";

// Logs this browser in. The Node answers with a cookie that no script can read. The file steps.js must be loaded first.

const apiPath = "/api/";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so you cannot log in here. Open this page in "
    + "the home network of the Node or through a VPN.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  wrongLogin: "The username, the password or the code is wrong. Each code works only once, so wait for the next one "
    + "before you try again.",
  waitingForApproval: "The operator of the Node still has to approve your account. Please try again later.",
  suspended: "The operator of the Node has suspended your account. Reason: {reason}\nIf you disagree, contact the "
    + "operator. The address is in the legal information below.",
  tooManyTries: "There were too many tries. Please try again in {wait}.",
};

/** Helps people to recognise their devices later. More than this is not sent. */
function nameDevice()
{
  const agent = navigator.userAgent;
  const browsers = [["Firefox/", "Firefox"], ["Edg/", "Edge"], ["OPR/", "Opera"], ["Chrome/", "Chrome"],
    ["Safari/", "Safari"]];
  const systems = [["Android", "Android"], ["iPhone", "iPhone"], ["iPad", "iPad"], ["Windows", "Windows"],
    ["Mac OS", "macOS"], ["Linux", "Linux"]];
  const browser = browsers.find(([sign]) => agent.includes(sign))?.[1] ?? "Browser";
  const system = systems.find(([sign]) => agent.includes(sign))?.[1];
  return system ? `${browser} on ${system}` : browser;
}

onSubmit("step-login", async () =>
{
  const completed = await ask("login",
  {
    username: valueOf("username").trim(),
    password: passwordOf("password"),
    code: valueOf("code"),
    deviceName: nameDevice(),
    isBrowser: true,
  });

  byId("code").value = "";
  if (completed)
  {
    clearPasswords();
    location.replace("/account/");
  }
});

async function start()
{
  const state = await ask("login");
  if (state)
  {
    byId("node-name").textContent = state.nodeName;
    byId("unencrypted").hidden = state.isEncrypted;
    showStep("step-login");
  }
}

start();
