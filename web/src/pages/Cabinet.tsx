import { useEffect, useState, type FormEvent } from "react";
import { api, errorText, type Me } from "../api";
import { certStatusClass, certStatusRu, fmtDates, statusClass, statusRu, type Certificate, type EnrollmentStatus } from "../format";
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
    me.isSuperAdmin ? "суперадмин" : me.isAdmin && "администратор",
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
          <dd>{roles.length ? roles.join(", ") : "-"}</dd>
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
              <p className="muted">Если вы ведёте курсы DEG, подайте заявку - администратор подтвердит.</p>
              <button className="btn" onClick={requestTeacher}>
                Я преподаватель
              </button>
            </>
          )}
          {error && <p className="error">{error}</p>}
        </div>
      )}

      {me.viaEds && me.teacherStatus === "Approved" && (
        <p>
          <Link to="/teach" className="btn btn-secondary">
            Курсы, которые я веду
          </Link>
        </p>
      )}

      <MyCourses />

      <MyCertificates />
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

type MyEnrollment = {
  id: string;
  status: EnrollmentStatus;
  isPaid: boolean;
  course: { id: string; index: string; title: string; startDate: string | null; endDate: string | null; hours: number };
};

function MyCourses() {
  const [rows, setRows] = useState<MyEnrollment[] | null>(null);

  useEffect(() => {
    api<MyEnrollment[]>("/api/me/enrollments")
      .then(setRows)
      .catch(() => setRows([]));
  }, []);

  return (
    <div className="card">
      <h2>Мои курсы</h2>
      {rows?.length === 0 && (
        <p className="muted">
          Вы ещё не записаны ни на один курс. <Link to="/courses">Посмотреть курсы</Link>
        </p>
      )}
      {rows?.map((r) => (
        <div key={r.id} className="list-row">
          <div>
            <Link to={`/courses/${r.course.id}`}>
              <b>{r.course.title}</b>
            </Link>
            <div className="muted small">
              {r.course.index} · {fmtDates(r.course.startDate, r.course.endDate)} · {r.course.hours} ч
            </div>
          </div>
          <span className={statusClass[r.status]}>{statusRu[r.status]}</span>
        </div>
      ))}
    </div>
  );
}

function MyCertificates() {
  const [rows, setRows] = useState<Certificate[] | null>(null);

  useEffect(() => {
    api<Certificate[]>("/api/me/certificates")
      .then(setRows)
      .catch(() => setRows([]));
  }, []);

  if (!rows || rows.length === 0) return null;

  return (
    <div className="card">
      <h2>Мои сертификаты</h2>
      {rows.map((c) => (
        <div key={c.id} className="list-row">
          <div>
            <b>{c.courseTitle}</b>
            <div className="muted small">
              № {c.number} · {c.hours} ч
            </div>
          </div>
          <div className="row">
            <span className={certStatusClass[c.status]}>{certStatusRu[c.status]}</span>
            {c.status === "Valid" && (
              <>
                <a className="btn btn-small" href={`/api/certificates/${c.id}/pdf`} target="_blank" rel="noreferrer">
                  Скачать PDF
                </a>
                <Link to={`/verify/${c.number}`}>Проверка</Link>
              </>
            )}
          </div>
        </div>
      ))}
    </div>
  );
}
