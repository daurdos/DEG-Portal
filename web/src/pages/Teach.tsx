import { useCallback, useEffect, useState } from "react";
import { api, errorText } from "../api";
import { useAuth } from "../auth";
import { fmtDates, fmtDateTime, languageRu, statusClass, statusRu, type CourseSummary, type EnrollmentRow, type EnrollmentStatus } from "../format";
import { Link } from "../router";

/** Список курсов преподавателя */
export function TeachList() {
  const { me } = useAuth();
  const [rows, setRows] = useState<{ course: CourseSummary; listeners: number }[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api<{ course: CourseSummary; listeners: number }[]>("/api/teacher/courses")
      .then(setRows)
      .catch((e) => setError(errorText(e)));
  }, []);

  if (!me?.viaEds) return <p>Раздел для преподавателей. <Link to="/login?eds=1">Войдите по ЭЦП</Link>.</p>;

  return (
    <section>
      <h1>Мои курсы (преподаю)</h1>
      {error && <p className="error">{error}</p>}
      {rows?.length === 0 && <p className="muted">Вас пока не назначили ни на один курс. Это делает администратор.</p>}
      <div className="grid-2">
        {rows?.map(({ course: c, listeners }) => (
          <Link key={c.id} to={`/teach/${c.id}`} className="card course-card">
            <div className="muted small">{c.index}</div>
            <h2>{c.title}</h2>
            <div className="small muted">
              {fmtDates(c.startDate, c.endDate)} · {c.hours} ч · {languageRu[c.language]}
            </div>
            <div className="small">Слушателей: {listeners}</div>
          </Link>
        ))}
      </div>
    </section>
  );
}

/** Слушатели одного курса: преподаватель отмечает, кто завершил */
export function TeachCourse({ id }: { id: string }) {
  const [course, setCourse] = useState<CourseSummary | null>(null);
  const [rows, setRows] = useState<EnrollmentRow[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setCourse(await api<CourseSummary>(`/api/courses/${id}`));
      setRows(await api<EnrollmentRow[]>(`/api/teacher/courses/${id}/enrollments`));
    } catch (e) {
      setError(errorText(e));
    }
  }, [id]);

  useEffect(() => {
    void load();
  }, [load]);

  const mark = async (enrollmentId: string, status: EnrollmentStatus) => {
    setError(null);
    try {
      await api(`/api/teacher/enrollments/${enrollmentId}/status`, { body: { status } });
      await load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  const active = rows.filter((r) => r.status !== "Applied" && r.status !== "Rejected");
  const waiting = rows.length - active.length;

  return (
    <section className="wide">
      <p className="small">
        <Link to="/teach">← Мои курсы</Link>
      </p>
      {course && (
        <>
          <div className="muted">{course.index}</div>
          <h1>{course.title}</h1>
        </>
      )}
      {error && <p className="error">{error}</p>}
      <p className="muted small">
        Здесь видны зачисленные слушатели. Отметьте, кто завершил курс - по этим отметкам будут готовиться сертификаты.
        {waiting > 0 && ` Ещё ${waiting} - ждут зачисления администратором.`}
      </p>
      <table className="table">
        <thead>
          <tr>
            <th>ФИО</th>
            <th>Статус</th>
            <th>Изменён</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {active.map((r) => (
            <tr key={r.id}>
              <td>
                <b>{r.fullName}</b>
                {r.email && <div className="muted small">{r.email}</div>}
              </td>
              <td>
                <span className={statusClass[r.status]}>{statusRu[r.status]}</span>
              </td>
              <td className="small">{fmtDateTime(r.statusChangedAt)}</td>
              <td className="actions">
                {r.status !== "Completed" && (
                  <button className="btn btn-small" onClick={() => mark(r.id, "Completed")}>
                    Завершил
                  </button>
                )}
                {r.status !== "NotCompleted" && (
                  <button className="link-button" onClick={() => mark(r.id, "NotCompleted")}>
                    Не завершил
                  </button>
                )}
                {r.status !== "Enrolled" && (
                  <button className="link-button" onClick={() => mark(r.id, "Enrolled")}>
                    Вернуть «зачислен»
                  </button>
                )}
              </td>
            </tr>
          ))}
          {active.length === 0 && (
            <tr>
              <td colSpan={4} className="muted">
                Зачисленных слушателей пока нет
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </section>
  );
}
