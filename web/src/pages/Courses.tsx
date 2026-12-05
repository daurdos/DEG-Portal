import { useEffect, useState } from "react";
import { api, errorText } from "../api";
import { fmtDates, fmtPrice, languageRu, statusClass, statusRu, type CourseSummary } from "../format";
import { Link } from "../router";

export function CourseCard({ c }: { c: CourseSummary }) {
  return (
    <Link to={`/courses/${c.id}`} className="card course-card">
      <div className="muted small">{c.index}</div>
      <h2>{c.title}</h2>
      <div className="small muted">
        {fmtDates(c.startDate, c.endDate)} · {c.hours} ч · {languageRu[c.language]}
        {c.price !== null && ` · ${fmtPrice(c.price)}`}
      </div>
      {c.teachers.length > 0 && <div className="small">Преподаватели: {c.teachers.map((t) => t.fullName).join(", ")}</div>}
      <div className="row small">
        {c.myEnrollment ? (
          <span className={statusClass[c.myEnrollment.status]}>Вы {statusRu[c.myEnrollment.status]}</span>
        ) : c.enrollmentOpen ? (
          <span className="badge ok">идёт запись</span>
        ) : (
          <span className="badge light">запись закрыта</span>
        )}
      </div>
    </Link>
  );
}

type ArchiveCourse = { title: string; startDate: string | null; endDate: string | null; hoursMin: number; hours: number; graduates: number };

export default function Courses() {
  const [courses, setCourses] = useState<CourseSummary[] | null>(null);
  const [archive, setArchive] = useState<ArchiveCourse[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api<CourseSummary[]>("/api/courses")
      .then(setCourses)
      .catch((e) => setError(errorText(e)));
    api<ArchiveCourse[]>("/api/courses/archive")
      .then(setArchive)
      .catch(() => setArchive([]));
  }, []);

  return (
    <section>
      <h1>Курсы</h1>
      {error && <p className="error">{error}</p>}
      {courses === null && !error && <p className="muted">Загрузка…</p>}
      {courses?.length === 0 && <p className="muted">Пока нет опубликованных курсов.</p>}
      <div className="grid-2">
        {courses?.map((c) => (
          <CourseCard key={c.id} c={c} />
        ))}
      </div>

      {archive.length > 0 && (
        <>
          <h2 className="section-title">Завершённые курсы</h2>
          <p className="muted small">Курсы, проведённые до запуска портала. Сертификаты их выпускников можно проверить по номеру или ФИО.</p>
          <table className="table">
            <thead>
              <tr>
                <th>Курс</th>
                <th>Сроки</th>
                <th>Часы</th>
                <th>Выпускников</th>
              </tr>
            </thead>
            <tbody>
              {archive.map((a, i) => (
                <tr key={i}>
                  <td>{a.title}</td>
                  <td className="small nowrap">{fmtDates(a.startDate, a.endDate)}</td>
                  <td className="nowrap">{a.hours === 0 ? "-" : a.hoursMin > 0 && a.hoursMin !== a.hours ? `${a.hoursMin}-${a.hours}` : a.hours}</td>
                  <td>{a.graduates}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </section>
  );
}
