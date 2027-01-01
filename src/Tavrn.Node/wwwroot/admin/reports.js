"use strict";

// The part of the page for Node Admins that is about reports. The files steps.js and admin.js are needed as well.

async function decideReport(report, title, { isUpheld, deletesMessage })
{
  byId("decide-title").textContent = title;
  const answer = await askInDialog("decide-report", "decide-answer");
  if (answer === null)
  {
    return;
  }

  const decided = await ask("/reports/decide", { id: report.id, isUpheld, answer, deletesMessage });
  if (decided)
  {
    await refresh();
    showNotice(decided.unreachedEmail
      ? `The report is decided, but the Node could not send an email. Please write to ${decided.unreachedEmail} `
        + "yourself now, because the Node has deleted the address."
      : "The report is decided.");
  }
}

/** Says who has reported what, and where. */
function describeReport({ server, place, reporter, email, isAboutMessage })
{
  if (!server)
  {
    const contact = [reporter, email].filter((part) => part !== "").join(", ");
    return `Public form, ${contact || "without a name"}. Place: ${place}`;
  }

  return isAboutMessage
    ? `${reporter} about a message in ${place || "a deleted channel"} on ${server}`
    : `${reporter} about the Server ${server}`;
}

function showReport(report)
{
  const item = createElement("li", createElement("strong", describeReport(report)), createElement("br"),
    `Reported on ${showDate(report.reportedAt)}`);
  const reason = createElement("p", report.reason);
  reason.className = "lines";
  item.append(reason);
  if (report.text !== null)
  {
    const message = createElement("p", `${report.author || "Deleted user"}: ${report.text}`);
    message.className = "box lines";
    item.append(message, createButton("Delete message", () =>
      decideReport(report, "Delete the message", { isUpheld: true, deletesMessage: true })));
  }
  else if (report.isAboutMessage)
  {
    item.append(createElement("p", "The message is already deleted."));
  }

  item.append(
    createButton("Report is right", () =>
      decideReport(report, "The report is right", { isUpheld: true, deletesMessage: false })),
    createButton("No reason to act", () =>
      decideReport(report, "There is no reason to act", { isUpheld: false, deletesMessage: false })));
  return item;
}

async function refreshReports()
{
  const list = await ask("/reports");
  if (list)
  {
    showList("reports", "no-reports", list.reports.map(showReport));
    byId("more-reports").hidden = !list.hasMore;
  }
}
