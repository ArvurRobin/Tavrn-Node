"use strict";

// The form for people without an account who have found something illegal. Nothing is stored in the browser. The file
// steps.js must be loaded first.

const apiPath = "/api/report";
const errorTexts =
{
  httpsNeeded: "You are connected over the internet without encryption, so you cannot send the form. Please write to the "
    + "operator instead. The address is in the legal information.",
  invalidRequest: "The Node did not understand the request. Please reload the page.",
  notPublic: "This Node has no public form any more. Please write to the operator instead.",
  invalidReport: "Please say where the content is and why it is illegal, and confirm that it is correct.",
  invalidEmail: "This is not a valid email address.",
  tooManyReports: "There are too many reports at the moment. Please try again in an hour, or write to the operator.",
};

onSubmit("report", async () =>
{
  const result = await ask("",
  {
    place: valueOf("place"),
    reason: valueOf("reason"),
    name: valueOf("name"),
    email: valueOf("email"),
    isHonest: byId("is-honest").checked,
  });
  if (result)
  {
    showStep("");
    byId("finished-text").textContent = result.isConfirmedByEmail
      ? "The Node has sent you a confirmation by email. The operator will check your report and write to you."
      : "The operator will check it. The Node has not sent you an email, so please note down today's date.";
    byId("finished").hidden = false;
  }
});

async function start()
{
  const state = await ask("");
  if (state)
  {
    byId(state.isOpen ? "report" : "closed").hidden = false;
  }
}

start();
