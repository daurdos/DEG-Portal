import { useState, type FormEvent } from "react";
import { api, errorText, type Me } from "../api";
import { useAuth } from "../auth";
import { Link } from "../router";

const teacherText: Record<Me["teacherStatus"], string> = {
  None: "",
  Pending: "Заявка на роль преподавателя отправлена, ждёт подтверждения администратора.",
  Approved: "Вы преподаватель.",
  Rejected: "Заявка на роль преподавателя отклонена. Можно подать снова.",
};

export default function Cabinet() {
  const { me, setMe } = useAuth();
  const [error, setError] = useState<string | null>(null);

  if (!me) {
    return (
      <p>
        <Link to="/login">Войдите</Link>, чтобы открыть кабинет.
      </p>
    );
  }

  const roles = [
    me.isAdmin && "администратор",
    me.isDirector && "генеральный директор",
    me.teacherStatus === "Approved" && "преподаватель",
    me.email && "слушатель",
  ].filter(Boolean) as string[];

  const requestTeacher = async () => {
    setError(null);
    try {
      setMe(await api<Me>("/api/me/teacher-request", { method: "POST" }));
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <section>
      <h1>Личный кабинет</h1>

      <div className="card">
        <h2>{me.fullName}</h2>
        <dl className="props">
          {me.email && (
            <>
              <dt>Почта</dt>
              <dd>{me.email}</dd>
            </>
          )}
          {me.hasEds && (
            <>
              <dt>ИИН</dt>
              <dd>{me.iinMasked}</dd>
            </>
          )}
          {me.organizationName && (
            <>
              <dt>Организация</dt>
              <dd>
                {me.organizationName}
                {me.bin && ` (БИН ${me.bin})`}
              </dd>
            </>
          )}
          <dt>Роли</dt>
          <dd>{roles.length ? roles.join(", ") : "—"}</dd>
          <dt>Вход</dt>
          <dd>{me.viaEds ? "по ЭЦП" : "по почте и паролю"}</dd>
        </dl>
      </div>

      {!me.hasEds && <EditName />}

      {me.email && !me.viaEds && (
        <p>
          <Link to="/change-password">Сменить пароль</Link>
        </p>
      )}

      {me.viaEds && (
        <div className="card">
          <h2>Преподаватель</h2>
          {me.teacherStatus !== "None" && <p>{teacherText[me.teacherStatus]}</p>}
          {(me.teacherStatus === "None" || me.teacherStatus === "Rejected") && (
            <>
              <p className="muted">Если вы ведёте курсы DEG, подайте заявку — администратор подтвердит.</p>
              <button className="btn" onClick={requestTeacher}>
                Я преподаватель
              </button>
            </>
          )}
          {error && <p className="error">{error}</p>}
        </div>
      )}

      <div className="card muted">Мои курсы и сертификаты появятся здесь на следующих этапах.</div>
    </section>
  );
}

function EditName() {
  const { me, setMe } = useAuth();
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState(me?.fullName ?? "");
  const [error, setError] = useState<string | null>(null);

  const save = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    try {
      setMe(await api<Me>("/api/me/profile", { method: "PUT", body: { fullName: name } }));
      setEditing(false);
    } catch (err) {
      setError(errorText(err));
    }
  };

  if (!editing) {
    return (
      <p>
        <button className="link-button" onClick={() => setEditing(true)}>
          Исправить ФИО
        </button>
      </p>
    );
  }

  return (
    <form className="card form" onSubmit={save}>
      <label>
        ФИО полностью (как в сертификате)
        <input value={name} onChange={(e) => setName(e.target.value)} required />
      </label>
      {error && <p className="error">{error}</p>}
      <div className="row">
        <button className="btn">Сохранить</button>
        <button type="button" className="link-button" onClick={() => setEditing(false)}>
          Отмена
        </button>
      </div>
    </form>
  );
}
