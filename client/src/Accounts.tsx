import { useEffect, useState } from "react";
import { api, Badge, type Person } from "./shared";

type Account = Person & { roles: string[]; active: boolean };
type Props = {
  token: string;
  userId: string;
  refresh: number;
  busy: boolean;
  editRole: (account: Account) => void;
  setActive: (account: Account, active: boolean) => void;
  remove: (account: Account) => void;
};

export function AccountList({
  token,
  userId,
  refresh,
  busy,
  editRole,
  setActive,
  remove,
}: Props) {
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError("");
    api<Account[]>("accounts", token, "GET", undefined, controller.signal)
      .then(setAccounts)
      .catch((problem) => {
        if (!controller.signal.aborted) setError(problem.message);
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [token, refresh, retry]);

  if (error)
    return (
      <p role="alert" className="error">
        {error}{" "}
        <button onClick={() => setRetry((value) => value + 1)}>Retry</button>
      </p>
    );
  if (loading)
    return (
      <p role="status" className="empty-small">
        Loading accounts...
      </p>
    );

  return (
    <section className="panel directory" aria-label="Employee accounts">
      <table>
        <thead>
          <tr>
            <th>Employee</th>
            <th>Role</th>
            <th>Status</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          {accounts.map((account) => (
            <tr key={account.id}>
              <td>
                <strong>{account.displayName}</strong>
                <br />
                <small>
                  {account.email} · {account.department}
                </small>
              </td>
              <td>{account.roles.join(", ")}</td>
              <td>
                <Badge>{account.active ? "Active" : "Deactivated"}</Badge>
              </td>
              <td>
                {account.id === userId ? (
                  "Your account"
                ) : (
                  <div className="actions">
                    <button
                      className="secondary"
                      disabled={busy}
                      onClick={() => editRole(account)}
                    >
                      Edit role
                    </button>
                    <button
                      className="secondary"
                      disabled={busy}
                      onClick={() => {
                        if (
                          !account.active ||
                          window.confirm(
                            "Deactivate " +
                              account.displayName +
                              "? They will be signed out.",
                          )
                        )
                          setActive(account, !account.active);
                      }}
                    >
                      {account.active ? "Deactivate" : "Reactivate"}
                    </button>
                    <button
                      className="secondary"
                      disabled={busy}
                      onClick={() => {
                        if (
                          window.confirm(
                            "Delete the account for " +
                              account.displayName +
                              "? This permanently removes sign-in access and keeps their employment records.",
                          )
                        )
                          remove(account);
                      }}
                    >
                      Delete
                    </button>
                  </div>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}
