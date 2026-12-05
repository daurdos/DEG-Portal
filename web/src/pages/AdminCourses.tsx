import { useCallback, useEffect, useState, type FormEvent } from "react";
import { api, errorText } from "../api";
import { useAuth } from "../auth";
import {
  fmtDates,
  fmtDateTime,
  languageRu,
  statusClass,
  statusRu,
  type CourseFull,
  type CourseSummary,
  type EnrollmentRow,
  type EnrollmentStatus,
} from "../format";
import { Link, navigate } from "../router";

function useIsAdmin() {
  const { me } = useAuth();
  return !!me?.isManager && me.viaEds;
}

const NoAccess = () => (
  <p>
    Раздел для администратора и генерального директора. <Link to="/login?eds=1">Войдите по ЭЦП</Link>.
  </p>
);

/** Список курсов в админке */
export function AdminCourseList() {
  const isAdmin = useIsAdmin();
  const [rows, setRows] = useState<{ course: CourseSummary; stats: Record<EnrollmentStatus, number> }[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!isAdmin) return;
    api<{ course: CourseSummary; stats: Record<EnrollmentStatus, number> }[]>("/api/admin/courses")
      .then(setRows)
      .catch((e) => setError(errorText(e)));
  }, [isAdmin]);

  if (!isAdmin) return <NoAccess />;

  return (
    <section className="wide">
      <div className="row space">
        <h1>Курсы</h1>
        <Link to="/admin/courses/new" className="btn">
          + Новый курс
        </Link>
      </div>
      {error && <p className="error">{error}</p>}
      <table className="table">
        <thead>
          <tr>
            <th>Индекс</th>
            <th>Курс</th>
            <th>Даты</th>
            <th>Публикация</th>
            <th>Записаны</th>
            <th>Зачислены</th>
            <th>Завершили</th>
          </tr>
        </thead>
        <tbody>
          {rows?.map(({ course: c, stats }) => (
            <tr key={c.id}>
              <td className="nowrap">
                <Link to={`/admin/courses/${c.id}`}>{c.index}</Link>
              </td>
              <td>
                <Link to={`/admin/courses/${c.id}`}>
                  <b>{c.title}</b>
                </Link>
                <div className="muted small">
                  {c.hours} ч · {languageRu[c.language]}
                  {c.teachers.length > 0 && ` · ${c.teachers.map((t) => t.fullName).join(", ")}`}
                </div>
              </td>
              <td className="small">{fmtDates(c.startDate, c.endDate)}</td>
              <td className="small">
                {c.isPublished ? <span className="badge ok">опубликован</span> : <span className="badge light">черновик</span>}
                {c.enrollmentOpen && <span className="badge">запись открыта</span>}
              </td>
              <td>{stats.Applied}</td>
              <td>{stats.Enrolled}</td>
              <td>{stats.Completed}</td>
            </tr>
          ))}
          {rows?.length === 0 && (
            <tr>
              <td colSpan={7} className="muted">
                Курсов пока нет. Создайте первый.
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </section>
  );
}

type FormState = {
  title: string;
  language: "kk" | "ru" | "en";
  hours: string;
  startDate: string;
  endDate: string;
  price: string;
  description: string;
  syllabus: string;
  plan: string;
  schedule: string;
  isPublished: boolean;
  enrollmentOpen: boolean;
};

const emptyForm: FormState = {
  title: "",
  language: "ru",
  hours: "",
  startDate: "",
  endDate: "",
  price: "",
  description: "",
  syllabus: "",
  plan: "",
  schedule: "",
  isPublished: false,
  enrollmentOpen: false,
};

/** Создание и редактирование курса; для существующего - преподаватели и слушатели */
export function AdminCourseEdit({ id }: { id: string | null }) {
  const isAdmin = useIsAdmin();
  const [form, setForm] = useState<FormState>(emptyForm);
  const [index, setIndex] = useState<string | null>(null);
  const [teacherIds, setTeacherIds] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!isAdmin || !id) return;
    api<CourseFull>(`/api/admin/courses/${id}`)
      .then((c) => {
        setIndex(c.index);
        setTeacherIds(c.teachers.map((t) => t.userId));
        setForm({
          title: c.title,
          language: c.language,
          hours: String(c.hours),
          startDate: c.startDate ?? "",
          endDate: c.endDate ?? "",
          price: c.price === null ? "" : String(c.price),
          description: c.description,
          syllabus: c.syllabus,
          plan: c.plan,
          schedule: c.schedule,
          isPublished: c.isPublished,
          enrollmentOpen: c.enrollmentOpen,
        });
      })
      .catch((e) => setError(errorText(e)));
  }, [id, isAdmin]);

  if (!isAdmin) return <NoAccess />;

  const set = <K extends keyof FormState>(k: K, v: FormState[K]) => {
    setSaved(false);
    setForm((f) => ({ ...f, [k]: v }));
  };

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setBusy(true);
    const body = {
      ...form,
      hours: Number(form.hours) || 0,
      startDate: form.startDate || null,
      endDate: form.endDate || null,
      price: form.price === "" ? null : Number(form.price),
    };
    try {
      if (id) {
        await api(`/api/admin/courses/${id}`, { method: "PUT", body });
        setSaved(true);
      } else {
        const r = await api<{ id: string; index: string }>("/api/admin/courses", { body });
        navigate(`/admin/courses/${r.id}`, true);
      }
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!id || !window.confirm("Удалить курс? Это возможно, только пока на него никто не записался.")) return;
    try {
      await api(`/api/admin/courses/${id}`, { method: "DELETE" });
      navigate("/admin/courses");
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <section className="wide">
      <p className="small">
        <Link to="/admin/courses">← Все курсы</Link>
      </p>
      <h1>{id ? (index ?? "Курс") : "Новый курс"}</h1>
      {!id && <p className="muted small">Индекс курса (DEG-ГГГГ-NNNN) система присвоит при сохранении - по году начала курса.</p>}

      <form className="card form" onSubmit={submit}>
        <label>
          Название курса
          <input value={form.title} onChange={(e) => set("title", e.target.value)} required />
        </label>
        <div className="form-row">
          <label>
            Язык курса и сертификата
            <select value={form.language} onChange={(e) => set("language", e.target.value as FormState["language"])}>
              <option value="kk">казахский</option>
              <option value="ru">русский</option>
              <option value="en">английский</option>
            </select>
          </label>
          <label>
            Часов
            <input type="number" min={1} value={form.hours} onChange={(e) => set("hours", e.target.value)} required />
          </label>
          <label>
            Стоимость, ₸
            <input type="number" min={0} value={form.price} onChange={(e) => set("price", e.target.value)} placeholder="не указывать" />
          </label>
        </div>
        <div className="form-row">
          <label>
            Начало
            <input type="date" value={form.startDate} onChange={(e) => set("startDate", e.target.value)} />
          </label>
          <label>
            Окончание
            <input type="date" value={form.endDate} onChange={(e) => set("endDate", e.target.value)} />
          </label>
        </div>
        <label>
          Описание
          <textarea rows={4} value={form.description} onChange={(e) => set("description", e.target.value)} />
        </label>
        <label>
          Силлабус
          <textarea rows={6} value={form.syllabus} onChange={(e) => set("syllabus", e.target.value)} />
        </label>
        <label>
          План
          <textarea rows={6} value={form.plan} onChange={(e) => set("plan", e.target.value)} />
        </label>
        <label>
          График
          <textarea rows={4} value={form.schedule} onChange={(e) => set("schedule", e.target.value)} />
        </label>
        <label className="checkbox">
          <input type="checkbox" checked={form.isPublished} onChange={(e) => set("isPublished", e.target.checked)} />
          <span>Опубликован (виден в каталоге)</span>
        </label>
        <label className="checkbox">
          <input type="checkbox" checked={form.enrollmentOpen} onChange={(e) => set("enrollmentOpen", e.target.checked)} />
          <span>Запись открыта</span>
        </label>
        {error && <p className="error">{error}</p>}
        {saved && <p className="ok-text">Сохранено</p>}
        <div className="row">
          <button className="btn" disabled={busy}>
            {id ? "Сохранить" : "Создать курс"}
          </button>
          {id && (
            <button type="button" className="link-button danger" onClick={remove}>
              Удалить курс
            </button>
          )}
        </div>
      </form>

      {id && <TeachersPicker courseId={id} selected={teacherIds} onSaved={setTeacherIds} />}
      {id && <Enrollments courseId={id} />}
    </section>
  );
}

function TeachersPicker({ courseId, selected, onSaved }: { courseId: string; selected: string[]; onSaved: (ids: string[]) => void }) {
  const [teachers, setTeachers] = useState<{ id: string; fullName: string }[]>([]);
  const [picked, setPicked] = useState<string[]>(selected);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => setPicked(selected), [selected]);
  useEffect(() => {
    api<{ id: string; fullName: string }[]>("/api/admin/users?filter=teachers")
      .then(setTeachers)
      .catch((e) => setError(errorText(e)));
  }, []);

  const toggle = (uid: string) => {
    setSaved(false);
    setPicked((p) => (p.includes(uid) ? p.filter((x) => x !== uid) : [...p, uid]));
  };

  const save = async () => {
    setError(null);
    try {
      await api(`/api/admin/courses/${courseId}/teachers`, { method: "PUT", body: { userIds: picked } });
      onSaved(picked);
      setSaved(true);
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <div className="card form">
      <h2>Преподаватели курса</h2>
      <p className="muted small">
        Сертификат выдаётся, только когда его подписали все преподаватели курса и генеральный директор. Здесь - только
        подтверждённые преподаватели (<Link to="/admin/users">заявки</Link>).
      </p>
      {teachers.length === 0 && <p className="muted">Подтверждённых преподавателей пока нет.</p>}
      {teachers.map((t) => (
        <label key={t.id} className="checkbox">
          <input type="checkbox" checked={picked.includes(t.id)} onChange={() => toggle(t.id)} />
          <span>{t.fullName}</span>
        </label>
      ))}
      {error && <p className="error">{error}</p>}
      {saved && <p className="ok-text">Сохранено</p>}
      {teachers.length > 0 && (
        <div>
          <button className="btn btn-secondary" onClick={save}>
            Сохранить преподавателей
          </button>
        </div>
      )}
    </div>
  );
}

function Enrollments({ courseId }: { courseId: string }) {
  const [rows, setRows] = useState<EnrollmentRow[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setRows(await api<EnrollmentRow[]>(`/api/admin/courses/${courseId}/enrollments`));
    } catch (e) {
      setError(errorText(e));
    }
  }, [courseId]);

  useEffect(() => {
    void load();
  }, [load]);

  const update = async (id: string, body: { status?: EnrollmentStatus; isPaid?: boolean }) => {
    setError(null);
    try {
      await api(`/api/admin/enrollments/${id}`, { body });
      await load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <div className="card">
      <div className="row space">
        <h2>Слушатели ({rows.length})</h2>
        <div className="row small">
          <Link to={`/admin/certificates?course=${courseId}`}>Сертификаты курса</Link>
          {rows.length > 0 && <a href={`/api/admin/courses/${courseId}/enrollments.csv`}>Выгрузить в Excel (CSV)</a>}
        </div>
      </div>
      {error && <p className="error">{error}</p>}
      <table className="table">
        <thead>
          <tr>
            <th>ФИО</th>
            <th>Статус</th>
            <th>Оплачено</th>
            <th>Записался</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.id}>
              <td>
                <b>{r.fullName}</b>
                {r.email && <div className="muted small">{r.email}</div>}
              </td>
              <td>
                <select value={r.status} onChange={(e) => update(r.id, { status: e.target.value as EnrollmentStatus })}>
                  {(Object.keys(statusRu) as EnrollmentStatus[]).map((s) => (
                    <option key={s} value={s}>
                      {statusRu[s]}
                    </option>
                  ))}
                </select>
              </td>
              <td>
                <input type="checkbox" checked={r.isPaid} onChange={(e) => update(r.id, { isPaid: e.target.checked })} />
              </td>
              <td className="small">{fmtDateTime(r.createdAt)}</td>
              <td className="actions">
                {r.status === "Applied" && (
                  <button className="btn btn-small" onClick={() => update(r.id, { status: "Enrolled" })}>
                    Зачислить
                  </button>
                )}
                <span className={statusClass[r.status]}>{statusRu[r.status]}</span>
              </td>
            </tr>
          ))}
          {rows.length === 0 && (
            <tr>
              <td colSpan={5} className="muted">
                Пока никто не записался
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}
