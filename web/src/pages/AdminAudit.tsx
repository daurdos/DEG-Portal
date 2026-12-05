import { useEffect, useState } from "react";
import { api, errorText } from "../api";

type Entry = {
  id: number;
  at: string;
  actorName: string | null;
  action: string;
  targetType: string | null;
  targetId: string | null;
  details: string | null;
  ip: string | null;
};

const actions: Record<string, string> = {
  "user.register": "Регистрация слушателя",
  "user.register_eds": "Первый вход по ЭЦП",
  "user.login": "Вход",
  "user.login_failed": "Неудачный вход",
  "eds.login_failed": "Неудачный вход по ЭЦП",
  "user.password_changed": "Смена пароля",
  "user.password_reset": "Выдан временный пароль",
  "user.fullname_changed": "Изменено ФИО",
  "teacher.requested": "Заявка преподавателя",
  "teacher.approved": "Преподаватель подтверждён",
  "teacher.rejected": "Преподаватель отклонён / снят",
  "role.admin_bootstrap": "Назначен суперадмином (по настройкам)",
  "role.admin_granted": "Выданы права админа",
  "role.admin_revoked": "Сняты права админа",
  "role.director_granted": "Назначен директором",
  "role.director_revoked": "Снят с директора",
};

export default function AdminAudit() {
  const [rows, setRows] = useState<Entry[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api<Entry[]>("/api/admin/audit?take=300")
      .then(setRows)
      .catch((e) => setError(errorText(e)));
  }, []);

  return (
    <section className="wide">
      <h1>Журнал действий</h1>
      {error && <p className="error">{error}</p>}
      <table className="table">
        <thead>
          <tr>
            <th>Когда</th>
            <th>Кто</th>
            <th>Действие</th>
            <th>Подробности</th>
            <th>IP</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.id}>
              <td className="small nowrap">{new Date(r.at).toLocaleString("ru-RU")}</td>
              <td>{r.actorName ?? "-"}</td>
              <td>{actions[r.action] ?? r.action}</td>
              <td className="small">{r.details}</td>
              <td className="small muted">{r.ip}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}
