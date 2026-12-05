import { useCallback, useEffect, useState } from "react";
import { api, errorText, type TeacherStatus } from "../api";
import { useAuth } from "../auth";
import { Link } from "../router";

type AdminUser = {
  id: string;
  fullName: string;
  email: string | null;
  iin: string | null;
  bin: string | null;
  organizationName: string | null;
  isAdmin: boolean;
  isDirector: boolean;
  teacherStatus: TeacherStatus;
  createdAt: string;
  lastLoginAt: string | null;
};

const filters: [string, string][] = [
  ["all", "Все"],
  ["pending", "Заявки преподавателей"],
  ["teachers", "Преподаватели"],
  ["staff", "Вход по ЭЦП"],
  ["listeners", "Слушатели"],
];

const fmt = (d: string | null) => (d ? new Date(d).toLocaleString("ru-RU") : "-");

export default function AdminUsers() {
  const { me } = useAuth();
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [filter, setFilter] = useState("all");
  const [q, setQ] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [tempPassword, setTempPassword] = useState<{ name: string; password: string } | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      const params = new URLSearchParams({ filter, q });
      setUsers(await api<AdminUser[]>(`/api/admin/users?${params}`));
    } catch (e) {
      setError(errorText(e));
    }
  }, [filter, q]);

  useEffect(() => {
    const t = setTimeout(() => void load(), 250);
    return () => clearTimeout(t);
  }, [load]);

  if (!me?.isManager || !me.viaEds) {
    return (
      <p>
        Раздел для администратора и генерального директора. <Link to="/login?eds=1">Войдите по ЭЦП</Link>.
      </p>
    );
  }

  const act = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
      await load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  const resetPassword = (u: AdminUser) =>
    act(async () => {
      if (!window.confirm(`Выдать временный пароль для ${u.fullName}? Старый пароль перестанет работать.`)) return;
      const r = await api<{ temporaryPassword: string }>(`/api/admin/users/${u.id}/reset-password`, { method: "POST" });
      setTempPassword({ name: u.fullName, password: r.temporaryPassword });
    });

  return (
    <section className="wide">
      <h1>Пользователи</h1>

      {tempPassword && (
        <div className="notice">
          Временный пароль для <b>{tempPassword.name}</b>: <code className="big">{tempPassword.password}</code>
          <br />
          Передайте его слушателю. При входе он обязан сменить пароль. Больше этот пароль нигде не показывается.{" "}
          <button className="link-button" onClick={() => setTempPassword(null)}>
            Скрыть
          </button>
        </div>
      )}

      <div className="toolbar">
        <div className="chips">
          {filters.map(([k, label]) => (
            <button key={k} className={filter === k ? "chip active" : "chip"} onClick={() => setFilter(k)}>
              {label}
            </button>
          ))}
        </div>
        <input placeholder="Поиск: ФИО, почта, ИИН" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>

      {error && <p className="error">{error}</p>}

      <table className="table">
        <thead>
          <tr>
            <th>ФИО</th>
            <th>Вход</th>
            <th>Роли</th>
            <th>Последний вход</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {users.map((u) => (
            <tr key={u.id}>
              <td>
                <b>{u.fullName}</b>
                {u.organizationName && <div className="muted small">{u.organizationName}</div>}
              </td>
              <td className="small">
                {u.email && <div>{u.email}</div>}
                {u.iin && <div>ЭЦП, ИИН {u.iin}</div>}
              </td>
              <td className="small">
                {u.isAdmin && <span className="badge">админ</span>}
                {u.isDirector && <span className="badge">директор</span>}
                {u.teacherStatus === "Approved" && <span className="badge">преподаватель</span>}
                {u.teacherStatus === "Pending" && <span className="badge warn">заявка преподавателя</span>}
                {u.email && <span className="badge light">слушатель</span>}
              </td>
              <td className="small">{fmt(u.lastLoginAt)}</td>
              <td className="actions">
                {u.teacherStatus === "Pending" && (
                  <>
                    <button className="btn btn-small" onClick={() => act(() => api(`/api/admin/users/${u.id}/teacher`, { body: { approve: true } }))}>
                      Подтвердить
                    </button>
                    <button className="link-button" onClick={() => act(() => api(`/api/admin/users/${u.id}/teacher`, { body: { approve: false } }))}>
                      Отклонить
                    </button>
                  </>
                )}
                {u.teacherStatus === "Approved" && (
                  <button className="link-button" onClick={() => act(() => api(`/api/admin/users/${u.id}/teacher`, { body: { approve: false } }))}>
                    Снять преподавателя
                  </button>
                )}
                {u.iin && (
                  <>
                    {me.isSuperAdmin && (
                      <button className="link-button" onClick={() => act(() => api(`/api/admin/users/${u.id}/roles`, { body: { isDirector: !u.isDirector } }))}>
                        {u.isDirector ? "Снять директора" : "Сделать директором"}
                      </button>
                    )}
                    {me.isSuperAdmin && u.id !== me.id && (
                      <button className="link-button" onClick={() => act(() => api(`/api/admin/users/${u.id}/roles`, { body: { isAdmin: !u.isAdmin } }))}>
                        {u.isAdmin ? "Снять админа" : "Сделать админом"}
                      </button>
                    )}
                  </>
                )}
                {u.email && (
                  <button className="link-button" onClick={() => resetPassword(u)}>
                    Временный пароль
                  </button>
                )}
                {!u.iin && (
                  <button
                    className="link-button"
                    onClick={() =>
                      act(async () => {
                        const fullName = window.prompt("Исправить ФИО (так оно будет в сертификате):", u.fullName);
                        if (!fullName || fullName === u.fullName) return;
                        await api(`/api/admin/users/${u.id}/fullname`, { method: "PUT", body: { fullName } });
                      })
                    }
                  >
                    Исправить ФИО
                  </button>
                )}
              </td>
            </tr>
          ))}
          {users.length === 0 && (
            <tr>
              <td colSpan={5} className="muted">
                Никого не найдено
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </section>
  );
}
