import { useEffect, useRef, type FormEvent, type ReactNode } from "react";
import { X } from "lucide-react";
import type { Field } from "./modules";

export type Session = {
  token: string;
  expires: string;
  user: { id: string; displayName: string; roles: string[] };
};
export type Person = {
  id: string;
  displayName: string;
  department: string;
  email: string;
};
export type Related = {
  id?: number;
  employeeId?: string;
  action?: string;
  at?: string;
  actorId?: string;
  snapshot?: string;
  author?: string;
  message?: string;
};
export type Row = {
  id: number;
  [key: string]: string | number | boolean | Related[] | null | undefined;
};
export type Values = Record<string, unknown>;
export type Form = {
  title: string;
  fields: Field[];
  url: string;
  method?: string;
  initial?: Values;
  eligible?: string[];
};
export const today = () =>
  new Intl.DateTimeFormat("en-CA", {
    timeZone: "America/Los_Angeles",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(new Date());
export const formatDate = (value: unknown, compact = false) =>
  typeof value === "string" && value
    ? new Intl.DateTimeFormat("en-US", {
        timeZone: value.length === 10 ? "UTC" : "America/Los_Angeles",
        month: "short",
        day: "numeric",
        ...(compact ? {} : { year: "numeric" }),
      }).format(new Date(value.length === 10 ? value + "T00:00:00Z" : value))
    : "";
export const formatRange = (start: unknown, end: unknown) =>
  start === end
    ? formatDate(start)
    : formatDate(start, true) + " – " + formatDate(end);
export const related = (row: Row, key: string) =>
  Array.isArray(row[key]) ? (row[key] as Related[]) : [];
export const str = (value: unknown) =>
  typeof value === "string" || typeof value === "number" ? String(value) : "";

export async function api<T>(
  url: string,
  token?: string,
  method = "GET",
  body?: Values,
  signal?: AbortSignal,
): Promise<T> {
  const response = await fetch("/api/" + url, {
    method,
    signal,
    headers: {
      ...(token ? { Authorization: "Bearer " + token } : {}),
      ...(body ? { "Content-Type": "application/json" } : {}),
    },
    body: body ? JSON.stringify(body) : undefined,
  });
  if (!response.ok) {
    if (response.status === 401 && token)
      window.dispatchEvent(new Event("session-expired"));
    const raw = await response.text();
    let detail = "";
    try {
      const json = JSON.parse(raw);
      detail =
        json.message ||
        (json.errors && Object.values(json.errors).flat().join(" ")) ||
        (typeof json === "string" ? json : "");
    } catch {
      if (raw && !raw.startsWith("<")) detail = raw;
    }
    throw new Error(
      detail ||
        (response.status === 403
          ? "You do not have access to this action."
          : "Request failed (" + response.status + ")."),
    );
  }
  return response.status === 204
    ? (undefined as T)
    : ((await response.json()) as T);
}

export function Brand() {
  return (
    <div className="brand">
      <span className="brand-mark" aria-hidden="true">
        A
      </span>
      <span>
        <strong>AWG AMBASSADOR</strong>
        <small>EMPLOYEE PORTAL</small>
      </span>
    </div>
  );
}

export function Badge({ children }: { children: ReactNode }) {
  const status = str(children);
  const tone = [
    "Approved",
    "Published",
    "Resolved",
    "Confirmed",
    "Returned",
    "Acknowledged",
  ].includes(status)
    ? "green"
    : [
          "Pending",
          "Draft",
          "In progress",
          "Demonstration data",
          "Unclaimed",
        ].includes(status)
      ? "gold"
      : status === "Denied"
        ? "red"
        : "blue";
  return <span className={"badge " + tone}>{children}</span>;
}

export function Editor({
  form,
  people,
  management,
  busy,
  error,
  close,
  save,
}: {
  form: Form;
  people: Person[];
  management: boolean;
  busy: boolean;
  error: string;
  close: () => void;
  save: (values: Values) => void;
}) {
  const fields = form.fields.filter((field) => !field.management || management);
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const dialog = ref.current;
    dialog?.showModal();
    return () => dialog?.close();
  }, []);
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const values: Values = {};
    for (const field of fields) {
      const value = data.get(field.key);
      values[field.key] =
        field.type === "checkbox"
          ? data.has(field.key)
          : field.type === "number"
            ? value === ""
              ? null
              : Number(value)
            : field.optional && value === ""
              ? null
              : value;
    }
    save(values);
  }
  return (
    <dialog
      ref={ref}
      aria-labelledby="dialog-title"
      onCancel={(event) => {
        event.preventDefault();
        if (!busy) close();
      }}
    >
      <form onSubmit={submit}>
        <div className="dialog-heading">
          <h2 id="dialog-title">{form.title}</h2>
          <button
            type="button"
            className="icon-button"
            aria-label="Close"
            onClick={close}
            disabled={busy}
          >
            <X size={20} />
          </button>
        </div>
        {error && (
          <p role="alert" className="error">
            {error}
          </p>
        )}
        {fields.map((field) => {
          const value = str(form.initial?.[field.key]);
          const options =
            field.type === "employee"
              ? people
                  .filter((x) => !form.eligible || form.eligible.includes(x.id))
                  .map((x) => [x.id, x.displayName + " · " + x.department])
              : field.options?.map((x) => [x, x]);
          return (
            <label
              key={field.key}
              className={field.type === "checkbox" ? "checkbox" : ""}
            >
              {field.type === "checkbox" ? (
                <>
                  <input
                    type="checkbox"
                    name={field.key}
                    defaultChecked={Boolean(form.initial?.[field.key])}
                  />
                  {field.label}
                </>
              ) : (
                <>
                  <span>
                    {field.label}
                    {field.optional && <small> Optional</small>}
                  </span>
                  {options ? (
                    <select name={field.key} required defaultValue={value}>
                      <option value="">Select…</option>
                      {options.map(([id, name]) => (
                        <option key={id} value={id}>
                          {name}
                        </option>
                      ))}
                    </select>
                  ) : field.type === "textarea" ? (
                    <textarea
                      name={field.key}
                      defaultValue={value}
                      required={!field.optional}
                      rows={4}
                      maxLength={4000}
                    />
                  ) : (
                    <input
                      name={field.key}
                      type={field.type || "text"}
                      defaultValue={value}
                      required={!field.optional}
                      min={field.type === "number" ? 0 : undefined}
                    />
                  )}
                </>
              )}
            </label>
          );
        })}
        <div className="dialog-footer">
          <button
            type="button"
            className="secondary"
            onClick={close}
            disabled={busy}
          >
            Cancel
          </button>
          <button className="primary" disabled={busy}>
            {busy ? "Saving…" : "Save"}
          </button>
        </div>
      </form>
    </dialog>
  );
}
