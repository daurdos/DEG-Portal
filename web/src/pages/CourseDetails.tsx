import { useCallback, useEffect, useState } from "react";
import { api, errorText } from "../api";
import { useAuth } from "../auth";
import { fmtDates, fmtPrice, languageRu, statusClass, statusRu, type CourseFull } from "../format";
import { Link } from "../router";

export default function CourseDetails({ id }: { id: string }) {
  const { me } = useAuth();
  const [c, setC] = useState<CourseFull | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      setC(await api<CourseFull>(`/api/courses/${id}`));
    } catch (e) {
      setError(errorText(e));
    }
  }, [id]);

  useEffect(() => {
    void load();
  }, [load]);

  const act = async (method: "POST" | "DELETE") => {
    setError(null);
    setBusy(true);
    try {
      await api(`/api/courses/${id}/enroll`, { method });
      await load();
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  };

  if (!c) return error ? <p className="error">{error === "Ошибка 404" ? "Курс не найден" : error}</p> : <p className="muted">Загрузка…</p>;

  const isTeacher = !!me && c.teachers.some((t) => t.userId === me.id);

  return (
    <section>
      <p className="small">
        <Link to="/courses">← Все курсы</Link>
      </p>
      <div className="muted">{c.index}</div>
      <h1>{c.title}</h1>
      {!c.isPublished && <p className="notice">Курс не опубликован — его видят только администратор и преподаватели.</p>}

      <div className="card">
        <dl className="props">
          <dt>Даты</dt>
          <dd>{fmtDates(c.startDate, c.endDate)}</dd>
          <dt>Объём</dt>
          <dd>{c.hours} академических часов</dd>
          <dt>Язык</dt>
          <dd>{languageRu[c.language]}</dd>
          {c.price !== null && (
            <>
              <dt>Стоимость</dt>
              <dd>{fmtPrice(c.price)}</dd>
            </>
          )}
          {c.teachers.length > 0 && (
            <>
              <dt>Преподаватели</dt>
              <dd>{c.teachers.map((t) => t.fullName).join(", ")}</dd>
            </>
          )}
        </dl>

        <div className="enroll-box">
          {isTeacher ? (
            <span className="badge">Вы преподаёте этот курс</span>
          ) : c.myEnrollment ? (
            <div className="row">
              <span className={statusClass[c.myEnrollment.status]}>Вы {statusRu[c.myEnrollment.status]}</span>
              {c.myEnrollment.status === "Applied" && (
                <span className="muted small">Администратор свяжется с вами по оплате и зачислит на курс.</span>
              )}
              {c.myEnrollment.status === "Applied" && (
                <button className="link-button" disabled={busy} onClick={() => act("DELETE")}>
                  Отменить запись
                </button>
              )}
            </div>
          ) : !c.enrollmentOpen ? (
            <span className="muted">Запись на курс закрыта.</span>
          ) : me ? (
            <button className="btn" disabled={busy} onClick={() => act("POST")}>
              Записаться на курс
            </button>
          ) : (
            <span>
              <Link to="/register">Зарегистрируйтесь</Link> или <Link to="/login">войдите</Link>, чтобы записаться.
            </span>
          )}
          {error && <p className="error">{error}</p>}
        </div>
      </div>

      <TextBlock title="Описание" text={c.description} />
      <TextBlock title="Силлабус" text={c.syllabus} />
      <TextBlock title="План" text={c.plan} />
      <TextBlock title="График" text={c.schedule} />
    </section>
  );
}

function TextBlock({ title, text }: { title: string; text: string }) {
  if (!text) return null;
  return (
    <div className="card">
      <h2>{title}</h2>
      <div className="pre">{text}</div>
    </div>
  );
}
