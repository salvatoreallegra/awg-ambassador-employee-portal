import type { ReactNode } from "react";
import {
  employee,
  message,
  moduleFor,
  ticketStatus,
  type Page,
} from "./modules";
import {
  Badge,
  formatDate,
  formatRange,
  related,
  str,
  type Form,
  type Row,
  type Values,
} from "./shared";

type Props = {
  page: Page;
  row: Row;
  userId: string;
  management: boolean;
  busy: boolean;
  name: (id: unknown) => string;
  edit: (row: Row) => void;
  open: (form: Form) => void;
  mutate: (url: string, values?: Values) => void;
};

export function RecordCard({
  page,
  row,
  userId,
  management,
  busy,
  name,
  edit,
  open,
  mutate,
}: Props) {
  const url = moduleFor(page).path + "/" + row.id;
  const owns = row.employeeId === userId;
  const action = (label: string, suffix: string, values?: Values) => (
    <button
      className="secondary"
      disabled={busy}
      onClick={() => mutate(url + suffix, values)}
    >
      {label}
    </button>
  );
  const editButton = (label: string) => (
    <button className="secondary" onClick={() => edit(row)}>
      {label}
    </button>
  );
  let title = str(row.title) || str(row.category);
  let subtitle = "";
  let status = str(row.status);
  let details: ReactNode;
  let actions: ReactNode;
  switch (page) {
    case "time-off":
      title = formatRange(row.start, row.end);
      subtitle = management
        ? name(row.employeeId)
        : "Submitted " + formatDate(row.createdAt);
      details = str(row.reason);
      if (status === "Pending")
        actions = (
          <>
            {management && action("Approve", "/status", { status: "Approved" })}
            {management && action("Deny", "/status", { status: "Denied" })}
            {owns &&
              action("Cancel request", "/status", { status: "Cancelled" })}
          </>
        );
      break;
    case "incidents":
      title = str(row.warning);
      subtitle = [
        management ? name(row.employeeId) : "",
        formatDate(row.date),
        row.category,
      ]
        .filter(Boolean)
        .join(" · ");
      details = (
        <>
          <p>{str(row.description)}</p>
          <p>
            <strong>Corrective action</strong>
            <br />
            {str(row.correctiveAction)}
          </p>
          {row.employeeResponse && (
            <p>
              <strong>Employee response</strong>
              <br />
              {str(row.employeeResponse)}
            </p>
          )}
          {status === "Issued" && (
            <p className="muted">
              {row.acknowledgedAt
                ? "Receipt acknowledged " +
                  formatDate(row.acknowledgedAt) +
                  ". "
                : ""}
              Acknowledgment confirms receipt only.
            </p>
          )}
          {management && (
            <details>
              <summary>Audit history</summary>
              {related(row, "audit").map((entry) => (
                <details className="record-detail" key={entry.id}>
                  <summary>
                    {entry.action} · {name(entry.actorId)} ·{" "}
                    {entry.at
                      ? new Date(entry.at).toLocaleString("en-US", {
                          timeZone: "America/Los_Angeles",
                        }) + " PT"
                      : ""}
                  </summary>
                  <pre>
                    {JSON.stringify(
                      JSON.parse(entry.snapshot || "{}"),
                      null,
                      2,
                    )}
                  </pre>
                </details>
              ))}
            </details>
          )}
        </>
      );
      actions = (
        <>
          {management && editButton("Edit notice")}
          {management && status === "Draft" && action("Issue notice", "/issue")}
          {owns && status === "Issued" && (
            <>
              {!row.acknowledgedAt &&
                action("Acknowledge receipt", "/acknowledge", {
                  version: row.version,
                })}
              <button
                className="secondary"
                onClick={() =>
                  open({
                    title: "Written response",
                    fields: [message],
                    url: url + "/response",
                    initial: { message: row.employeeResponse },
                  })
                }
              >
                Write response
              </button>
            </>
          )}
        </>
      );
      break;
    case "payroll":
    case "suggestions":
      subtitle =
        (management ? name(row.employeeId) + " · " : "") +
        formatDate(row.createdAt);
      details = (
        <>
          <p>{str(row.description)}</p>
          {related(row, "replies").map((reply) => (
            <div className="reply" key={reply.id}>
              <strong>{reply.author}</strong>{" "}
              <small>{formatDate(reply.at)}</small>
              <p>{reply.message}</p>
            </div>
          ))}
        </>
      );
      actions = management && (
        <button
          className="secondary"
          onClick={() =>
            open({
              title: "Respond and update status",
              fields: [ticketStatus, message],
              url: url + "/reply",
              initial: { status },
            })
          }
        >
          Respond
        </button>
      );
      break;
    case "shifts": {
      const volunteers = related(row, "volunteers");
      const filled = row.filled || row.awardedEmployeeId;
      const volunteered =
        row.volunteered || volunteers.some((x) => x.employeeId === userId);
      status = filled ? "Confirmed" : volunteered ? "Volunteered" : "Available";
      subtitle = formatDate(row.date) + " · " + row.hours;
      details = (
        <>
          {row.details && <p>{str(row.details)}</p>}
          {management && (
            <p>
              {filled
                ? "Confirmed for " + name(row.awardedEmployeeId)
                : volunteers.length
                  ? "Volunteers: " +
                    volunteers.map((x) => name(x.employeeId)).join(", ")
                  : "No volunteers yet."}
            </p>
          )}
          {row.awardedToMe && <p>This shift is confirmed for you.</p>}
        </>
      );
      actions = (
        <>
          {!filled && !volunteered && action("Volunteer", "/volunteer")}
          {management && !filled && volunteers.length > 0 && (
            <button
              className="secondary"
              onClick={() =>
                open({
                  title: "Confirm shift coverage",
                  fields: [employee],
                  url: url + "/award",
                  eligible: volunteers.map((x) => str(x.employeeId)),
                })
              }
            >
              Select and confirm
            </button>
          )}
        </>
      );
      break;
    }
    case "announcements": {
      const receipts = related(row, "receipts");
      const acknowledged =
        row.acknowledged || receipts.some((x) => x.employeeId === userId);
      status = row.published
        ? acknowledged
          ? "Acknowledged"
          : "Published"
        : "Draft";
      details = (
        <>
          <p>{str(row.body)}</p>
          {row.requiresAcknowledgment && (
            <p className="muted">
              Acknowledgment required
              {management ? " · " + receipts.length + " received" : ""}
            </p>
          )}
          {management && receipts.length > 0 && (
            <details>
              <summary>View acknowledgments</summary>
              <ul>
                {receipts.map((receipt) => (
                  <li key={receipt.employeeId}>
                    {name(receipt.employeeId)} · {formatDate(receipt.at)}
                  </li>
                ))}
              </ul>
            </details>
          )}
        </>
      );
      actions = (
        <>
          {management && !row.published && action("Publish", "/publish")}
          {row.published &&
            row.requiresAcknowledgment &&
            !acknowledged &&
            action("Acknowledge", "/acknowledge")}
        </>
      );
      break;
    }
    case "lost-property":
      title = str(row.description);
      subtitle = formatDate(row.date) + " · Vehicle " + row.vehicle;
      status = row.returned ? "Returned" : "Unclaimed";
      details = (
        <>
          Storage location: {str(row.storage)}
          {management && row.passengerDetails && (
            <p>
              <strong>Confidential passenger details</strong>
              <br />
              {str(row.passengerDetails)}
            </p>
          )}
        </>
      );
      actions =
        management && !row.returned && action("Mark returned", "/return");
      break;
    case "events":
      subtitle = str(row.venue) + " · " + formatRange(row.start, row.end);
      status = row.demonstration ? "Demonstration data" : "";
      details =
        typeof row.attendance === "number"
          ? "Estimated attendance: " + row.attendance.toLocaleString()
          : "Attendance estimate unavailable";
      actions = management && editButton("Edit event");
      break;
    case "resources":
      subtitle = str(row.category);
      details = str(row.body);
      actions = management && editButton("Edit resource");
      break;
  }
  return (
    <article className="panel record">
      <div className="record-heading">
        <div>
          <h2>{title}</h2>
          <p className="muted">{subtitle}</p>
        </div>
        {status && <Badge>{status}</Badge>}
      </div>
      {details && <div className="record-content">{details}</div>}
      {actions && <div className="actions">{actions}</div>}
    </article>
  );
}
