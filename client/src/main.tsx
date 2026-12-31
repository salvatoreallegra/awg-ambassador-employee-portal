import {
  StrictMode,
  useCallback,
  useEffect,
  useState,
  type FormEvent,
} from "react";
import { createRoot } from "react-dom/client";
import {
  ArrowRight,
  CalendarDays,
  ChevronRight,
  CircleAlert,
  LogOut,
  Menu,
  Plus,
  ShieldCheck,
} from "lucide-react";
import { moduleFor, modules, type Page } from "./modules";
import {
  api,
  Brand,
  Editor,
  today,
  type Form,
  type Person,
  type Row,
  type Session,
  type Values,
} from "./shared";
import { Calendar, Dashboard, dashboardPaths } from "./Dashboard";
import { RecordCard } from "./Records";
import { AccountList } from "./Accounts";
import "./style.css";

const sections = ["Workspace", "Employee services", "Operations", "Company"];
function readPage(): Page {
  const hash = location.hash.slice(1);
  return Object.hasOwn(modules, hash) ? (hash as Page) : "overview";
}

function Login({ signedIn }: { signedIn: (session: Session) => void }) {
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError("");
    try {
      signedIn(await api<Session>("auth/login", undefined, "POST", values));
    } catch (problem) {
      setError((problem as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="login-layout">
      <div className="login-brand">
        <Brand />
        <div>
          <span className="eyebrow">LAS VEGAS · NEVADA</span>
          <h1>
            AWG Ambassador
            <br />
            employee portal
          </h1>
        </div>
      </div>
      <main className="login-main">
        <form onSubmit={submit}>
          <h2>Sign in</h2>
          <p className="muted">Use your AWG Ambassador portal credentials.</p>
          <label>
            Work email
            <input name="email" type="email" autoComplete="username" required />
          </label>
          <label>
            Password
            <input
              name="password"
              type="password"
              autoComplete="current-password"
              required
            />
          </label>
          {error && (
            <p role="alert" className="error">
              {error}
            </p>
          )}
          <button className="primary" disabled={busy}>
            {busy ? "Signing in…" : "Sign in"} <ArrowRight size={17} />
          </button>
        </form>
      </main>
    </div>
  );
}

function Portal({
  session,
  signOut,
}: {
  session: Session;
  signOut: () => void;
}) {
  const admin = session.user.roles.includes("Administrator");
  const management = admin || session.user.roles.includes("Manager");
  const [page, setPage] = useState<Page>(readPage);
  const [mobile, setMobile] = useState(false);
  const [form, setForm] = useState<Form | null>(null);
  const [people, setPeople] = useState<Person[]>([]);
  const [directoryError, setDirectoryError] = useState("");
  const [rows, setRows] = useState<Row[]>([]);
  const [summary, setSummary] = useState<Record<string, Row[]>>({});
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [actionError, setActionError] = useState("");
  const [notice, setNotice] = useState("");
  const [refresh, setRefresh] = useState(0);
  const [calendar, setCalendar] = useState(false);
  const [includePast, setIncludePast] = useState(false);
  const token = session.token;
  const current = page === "accounts" && !admin ? "overview" : page;
  const module = moduleFor(current);
  const name = (id: unknown) =>
    people.find((person) => person.id === id)?.displayName ||
    (id === session.user.id ? session.user.displayName : "Employee");

  useEffect(() => {
    const onHash = () => {
      if (readPage() === page) return;
      setPage(readPage());
      setRows([]);
      setMobile(false);
      setCalendar(false);
      setIncludePast(false);
      setForm(null);
      setNotice("");
      setActionError("");
    };
    window.addEventListener("hashchange", onHash);
    return () => window.removeEventListener("hashchange", onHash);
  }, [page]);
  useEffect(() => {
    const controller = new AbortController();
    setDirectoryError("");
    api<Person[]>("directory", token, "GET", undefined, controller.signal)
      .then(setPeople)
      .catch((problem) => {
        if (!controller.signal.aborted) setDirectoryError(problem.message);
      });
    return () => controller.abort();
  }, [token, refresh]);
  useEffect(() => {
    const controller = new AbortController();
    const load = <T,>(path: string) =>
      api<T>(path, token, "GET", undefined, controller.signal);
    setError("");
    setRows([]);
    setSummary({});
    setLoading(true);
    const request =
      current === "overview"
        ? Promise.all(dashboardPaths.map((path) => load<Row[]>(path))).then(
            (data) =>
              setSummary(
                Object.fromEntries(
                  dashboardPaths.map((path, i) => [path, data[i]]),
                ),
              ),
          )
        : module.path && current !== "accounts" && current !== "directory"
          ? load<Row[]>(
              module.path +
                (current === "events" && includePast
                  ? "?includePast=true"
                  : ""),
            ).then(setRows)
          : Promise.resolve();
    request
      .catch((problem) => {
        if (!controller.signal.aborted) setError(problem.message);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [current, module, token, refresh, includePast]);

  async function mutate(url: string, values?: Values, method = "POST") {
    setBusy(true);
    setNotice("");
    setActionError("");
    try {
      await api(url, token, method, values);
      setForm(null);
      setNotice("Changes saved.");
      setRefresh((value) => value + 1);
    } catch (problem) {
      setActionError((problem as Error).message);
    } finally {
      setBusy(false);
    }
  }

  function openForm(next: Form) {
    setActionError("");
    setForm(next);
  }
  function create(row?: Row) {
    if (!module.fields || !module.path || !module.action) return;
    openForm({
      title: row
        ? "Edit " +
          (current === "incidents"
            ? "notice"
            : current === "events"
              ? "event"
              : "resource")
        : module.action,
      fields: module.fields,
      url: module.path + (row ? "/" + row.id : ""),
      method: row ? "PUT" : "POST",
      initial:
        row ??
        (current === "time-off" ? { start: today(), end: today() } : undefined),
    });
  }

  const showAction = module.action && (!module.management || management);
  return (
    <div className="shell">
      <button
        className="skip-link"
        onClick={() => document.getElementById("content")?.focus()}
      >
        Skip to content
      </button>
      {mobile && (
        <button
          className="scrim"
          aria-label="Close navigation"
          onClick={() => setMobile(false)}
        />
      )}
      <aside className={mobile ? "sidebar open" : "sidebar"}>
        <Brand />
        <nav aria-label="Portal navigation">
          {sections.map((section) => (
            <div className="nav-group" key={section}>
              <p>{section}</p>
              {(Object.keys(modules) as Page[])
                .filter(
                  (key) =>
                    modules[key].section === section &&
                    (key !== "accounts" || admin),
                )
                .map((key) => {
                  const Icon = modules[key].icon;
                  return (
                    <a
                      key={key}
                      href={"#" + key}
                      onClick={() => setMobile(false)}
                      aria-current={key === current ? "page" : undefined}
                    >
                      <Icon size={18} />
                      {modules[key].title}
                    </a>
                  );
                })}
            </div>
          ))}
        </nav>
        <div className="sidebar-foot">
          <ShieldCheck size={17} /> Internal employee access
        </div>
      </aside>
      <div className="workspace">
        <header className="topbar">
          <div className="topbar-page">
            <button
              className="icon-button mobile-menu"
              aria-label="Open navigation"
              onClick={() => setMobile(true)}
            >
              <Menu size={22} />
            </button>
            <span>Employee portal</span>
            <ChevronRight size={14} />
            <strong>{module.title}</strong>
          </div>
          <div className="profile">
            <span className="avatar">
              {session.user.displayName
                .split(/\s+/)
                .slice(0, 2)
                .map((x) => x[0])
                .join("")
                .toUpperCase()}
            </span>
            <div>
              <strong>{session.user.displayName}</strong>
              <small>{session.user.roles.join(", ")}</small>
            </div>
            <button
              className="icon-button"
              aria-label="Sign out"
              title="Sign out"
              onClick={signOut}
            >
              <LogOut size={18} />
            </button>
          </div>
        </header>
        <main id="content" tabIndex={-1} className="content">
          <div className="page-heading">
            <div>
              <h1>
                {current === "overview" ? "Workspace overview" : module.title}
              </h1>
              {module.description && <p>{module.description}</p>}
            </div>
            <div className="actions">
              {current === "time-off" && management && (
                <button
                  className="secondary"
                  onClick={() => setCalendar((value) => !value)}
                >
                  <CalendarDays size={16} />
                  {calendar ? "Request list" : "View calendar"}
                </button>
              )}
              {current === "events" && management && (
                <label className="checkbox filter">
                  <input
                    type="checkbox"
                    checked={includePast}
                    onChange={(event) => setIncludePast(event.target.checked)}
                  />{" "}
                  Include past events
                </label>
              )}
              {showAction && (
                <button className="primary" onClick={() => create()}>
                  <Plus size={17} />
                  {module.action}
                </button>
              )}
            </div>
          </div>
          {(error || directoryError || (!form && actionError)) && (
            <div role="alert" className="error">
              <CircleAlert size={17} />
              {error || directoryError || actionError}{" "}
              <button
                onClick={() => {
                  setActionError("");
                  setRefresh((value) => value + 1);
                }}
              >
                Refresh
              </button>
            </div>
          )}
          {notice && (
            <p className="notice" role="status">
              {notice}
            </p>
          )}
          {current === "overview" ? (
            <Dashboard
              summary={summary}
              firstName={session.user.displayName.split(" ")[0]}
              loading={loading}
              failed={Boolean(error)}
            />
          ) : current === "directory" ? (
            <section className="panel directory">
              <table>
                <thead>
                  <tr>
                    <th>Employee</th>
                    <th>Department</th>
                    <th>Work email</th>
                  </tr>
                </thead>
                <tbody>
                  {people.map((person) => (
                    <tr key={person.id}>
                      <td>{person.displayName}</td>
                      <td>{person.department}</td>
                      <td>
                        <a href={"mailto:" + person.email}>{person.email}</a>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
          ) : current === "accounts" ? (
            <AccountList
              token={token}
              userId={session.user.id}
              refresh={refresh}
              busy={busy}
              editRole={(account) =>
                openForm({
                  title: "Change role for " + account.displayName,
                  url: "accounts/" + account.id + "/role",
                  method: "PUT",
                  fields: [
                    {
                      key: "role",
                      label: "Role",
                      options: ["Employee", "Manager", "Administrator"],
                    },
                  ],
                  initial: { role: account.roles[0] },
                })
              }
              setActive={(account, active) =>
                void mutate(
                  "accounts/" + account.id + "/status",
                  { active },
                  "PUT",
                )
              }
              remove={(account) =>
                void mutate("accounts/" + account.id, undefined, "DELETE")
              }
            />
          ) : calendar ? (
            <Calendar token={token} name={name} refresh={refresh} />
          ) : loading ? (
            <p role="status" className="empty-small">
              Loading…
            </p>
          ) : (
            !error &&
            (rows.length ? (
              <div className="records">
                {rows.map((row) => (
                  <RecordCard
                    key={row.id}
                    row={row}
                    page={current}
                    userId={session.user.id}
                    management={management}
                    busy={busy}
                    name={name}
                    edit={create}
                    open={openForm}
                    mutate={(url, values) => void mutate(url, values)}
                  />
                ))}
              </div>
            ) : (
              <div className="panel empty">
                <module.icon size={27} />
                <h2>No records yet</h2>
              </div>
            ))
          )}
        </main>
      </div>
      {form && (
        <Editor
          key={form.url}
          form={form}
          people={people}
          management={management}
          busy={busy}
          error={actionError}
          close={() => {
            setForm(null);
            setActionError("");
          }}
          save={(values) => void mutate(form.url, values, form.method)}
        />
      )}
    </div>
  );
}

function App() {
  const [session, setSession] = useState<Session | null>(() => {
    try {
      const saved = JSON.parse(
        sessionStorage.getItem("awg-session") || "null",
      ) as Session | null;
      return saved && Date.parse(saved.expires) > Date.now() ? saved : null;
    } catch {
      return null;
    }
  });
  const signOut = useCallback(() => {
    sessionStorage.removeItem("awg-session");
    setSession(null);
    location.hash = "overview";
  }, []);
  useEffect(() => {
    window.addEventListener("session-expired", signOut);
    const timer =
      session &&
      window.setTimeout(
        signOut,
        Math.max(0, Date.parse(session.expires) - Date.now()),
      );
    return () => {
      window.removeEventListener("session-expired", signOut);
      if (timer) window.clearTimeout(timer);
    };
  }, [session, signOut]);
  return session ? (
    <Portal session={session} signOut={signOut} />
  ) : (
    <Login
      signedIn={(value) => {
        sessionStorage.setItem("awg-session", JSON.stringify(value));
        setSession(value);
      }}
    />
  );
}
createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
