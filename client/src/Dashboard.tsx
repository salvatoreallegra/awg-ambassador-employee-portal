import { useEffect, useState } from "react";
import {
  ArrowRight,
  ArrowUpRight,
  CalendarDays,
  ChevronLeft,
  ChevronRight,
  Megaphone,
} from "lucide-react";
import { modules } from "./modules";
import { api, formatDate, str, today, type Row } from "./shared";

export const dashboardPaths = [
  "time-off",
  "shifts",
  "announcements",
  "events",
  "tickets/payroll",
];
export function Dashboard({
  firstName,
  summary,
  loading,
  failed,
}: {
  firstName: string;
  summary: Record<string, Row[]>;
  loading: boolean;
  failed: boolean;
}) {
  const metrics = [
    {
      page: "time-off",
      count: (summary["time-off"] || []).filter((x) => x.status === "Pending")
        .length,
      label: "Pending time off",
    },
    {
      page: "shifts",
      count: (summary.shifts || []).filter(
        (x) => !x.filled && !x.awardedEmployeeId,
      ).length,
      label: "Available shifts",
    },
    {
      page: "payroll",
      count: (summary["tickets/payroll"] || []).filter(
        (x) => x.status !== "Resolved",
      ).length,
      label: "Active payroll inquiries",
    },
    {
      page: "events",
      count: (summary.events || []).length,
      label: "Upcoming Vegas events",
    },
  ] as const;
  const announcements = (summary.announcements || [])
    .filter((x) => x.published)
    .slice(0, 3);
  const events = (summary.events || []).slice(0, 3);
  return (
    <>
      <section className="welcome">
        <div>
          <span className="welcome-date">
            <CalendarDays size={15} />
            {new Intl.DateTimeFormat("en-US", {
              weekday: "long",
              month: "long",
              day: "numeric",
              year: "numeric",
              timeZone: "America/Los_Angeles",
            }).format(new Date())}
          </span>
          <h2>Welcome, {firstName}.</h2>
          <p>
            Check company updates, manage requests and see what’s coming up.
          </p>
          <a className="welcome-link" href="#time-off">
            Go to time off <ArrowRight size={16} />
          </a>
        </div>
        <div className="welcome-art" aria-hidden="true">
          <i />
          <i />
          <i />
          <i />
        </div>
      </section>
      <section className="metrics" aria-label="Workspace totals">
        {metrics.map((metric) => {
          const Icon = modules[metric.page].icon;
          return (
            <a
              key={metric.page}
              href={"#" + metric.page}
              className="panel metric"
            >
              <div>
                <span className="tile-icon">
                  <Icon size={20} />
                </span>
                <ArrowUpRight className="muted" size={17} />
              </div>
              <strong>{loading || failed ? "—" : metric.count}</strong>
              <span>{metric.label}</span>
            </a>
          );
        })}
      </section>
      <div className="overview-grid">
        <section className="panel overview-list">
          <div className="panel-heading">
            <h2>Company announcements</h2>
            <a href="#announcements">
              View all <ArrowRight size={15} />
            </a>
          </div>
          {announcements.length === 0 && (
            <p className="empty-small">
              {loading
                ? "Loading…"
                : failed
                  ? "Updates unavailable."
                  : "No published announcements."}
            </p>
          )}
          {announcements.map((row) => (
            <article key={row.id}>
              <span className="tile-icon">
                <Megaphone size={18} />
              </span>
              <div>
                <h3>{str(row.title)}</h3>
                <p>{str(row.body)}</p>
                {row.requiresAcknowledgment && (
                  <small>Acknowledgment required</small>
                )}
              </div>
            </article>
          ))}
        </section>
        <section className="panel overview-list">
          <div className="panel-heading">
            <h2>Las Vegas events</h2>
            <a href="#events">
              View all <ArrowRight size={15} />
            </a>
          </div>
          {events.length === 0 && (
            <p className="empty-small">
              {loading
                ? "Loading…"
                : failed
                  ? "Events unavailable."
                  : "No upcoming events."}
            </p>
          )}
          {events.map((row) => (
            <article key={row.id}>
              <time className="event-date">{formatDate(row.start, true)}</time>
              <div>
                <h3>{str(row.title)}</h3>
                <p>{str(row.venue)}</p>
                {row.demonstration && <small>Demonstration data</small>}
              </div>
            </article>
          ))}
        </section>
      </div>
    </>
  );
}

export function Calendar({
  token,
  name,
  refresh,
}: {
  token: string;
  name: (id: unknown) => string;
  refresh: number;
}) {
  const [month, setMonth] = useState(
    () => new Date(today().slice(0, 7) + "-01T00:00:00Z"),
  );
  const [rows, setRows] = useState<Row[]>([]);
  const [error, setError] = useState("");
  const year = month.getUTCFullYear();
  const index = month.getUTCMonth();
  const days = new Date(Date.UTC(year, index + 1, 0)).getUTCDate();
  const dateKey = (day: number) =>
    new Date(Date.UTC(year, index, day)).toISOString().slice(0, 10);
  const first = dateKey(1);
  const last = dateKey(days);
  useEffect(() => {
    const controller = new AbortController();
    setError("");
    setRows([]);
    api<Row[]>(
      "time-off/calendar?start=" + first + "&end=" + last,
      token,
      "GET",
      undefined,
      controller.signal,
    )
      .then(setRows)
      .catch((problem) => {
        if (!controller.signal.aborted) setError(problem.message);
      });
    return () => controller.abort();
  }, [first, last, token, refresh]);
  return (
    <section className="panel calendar">
      <div className="panel-heading">
        <h2>
          {month.toLocaleDateString("en-US", {
            month: "long",
            year: "numeric",
            timeZone: "UTC",
          })}
        </h2>
        <div className="actions">
          <button
            className="icon-button"
            aria-label="Previous month"
            onClick={() => setMonth(new Date(Date.UTC(year, index - 1, 1)))}
          >
            <ChevronLeft size={18} />
          </button>
          <button
            className="icon-button"
            aria-label="Next month"
            onClick={() => setMonth(new Date(Date.UTC(year, index + 1, 1)))}
          >
            <ChevronRight size={18} />
          </button>
        </div>
      </div>
      {error && (
        <p className="error" role="alert">
          {error}
        </p>
      )}
      <div className="calendar-scroll">
        <div className="calendar-grid">
          {["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"].map((day) => (
            <strong key={day}>{day}</strong>
          ))}
          {Array.from({ length: month.getUTCDay() }, (_, i) => (
            <div className="calendar-day blank" key={"blank" + i} />
          ))}
          {Array.from({ length: days }, (_, i) => {
            const day = dateKey(i + 1);
            return (
              <div className="calendar-day" key={day}>
                <span>{i + 1}</span>
                {rows
                  .filter((row) => str(row.start) <= day && str(row.end) >= day)
                  .map((row) => (
                    <span
                      className={
                        "calendar-entry " +
                        (row.status === "Approved" ? "green" : "gold")
                      }
                      key={row.id}
                    >
                      {name(row.employeeId)} · {str(row.status)}
                    </span>
                  ))}
              </div>
            );
          })}
        </div>
      </div>
    </section>
  );
}
