import { useEffect, useState } from "react";
import { api } from "../api";
import { useAuth } from "../auth";
import type { CourseSummary } from "../format";
import { Link } from "../router";
import { CourseCard } from "./Courses";

export default function Home() {
  const { me } = useAuth();
  const [courses, setCourses] = useState<CourseSummary[]>([]);

  useEffect(() => {
    api<CourseSummary[]>("/api/courses")
      .then((list) => setCourses(list.filter((c) => c.enrollmentOpen).slice(0, 4)))
      .catch(() => setCourses([]));
  }, []);

  return (
    <section>
      <h1>Портал Digital Experts Group</h1>
      <p className="lead">Регистрация на курсы и сертификаты с подписью ЭЦП.</p>

      {!me && (
        <div className="grid-2">
          <div className="card">
            <h2>Слушателям</h2>
            <p className="muted">Регистрация по почте и паролю. Здесь вы записываетесь на курсы и получаете сертификаты.</p>
            <div className="row">
              <Link to="/register" className="btn">
                Зарегистрироваться
              </Link>
              <Link to="/login">Войти</Link>
            </div>
          </div>
          <div className="card">
            <h2>Преподавателям и сотрудникам</h2>
            <p className="muted">Вход по ЭЦП через NCALayer. Понадобится ключ аутентификации (AUTH_…).</p>
            <Link to="/login?eds=1" className="btn btn-secondary">
              Войти по ЭЦП
            </Link>
          </div>
        </div>
      )}

      {courses.length > 0 && (
        <>
          <div className="row space" style={{ marginTop: 24 }}>
            <h2>Идёт запись</h2>
            <Link to="/courses">Все курсы →</Link>
          </div>
          <div className="grid-2">
            {courses.map((c) => (
              <CourseCard key={c.id} c={c} />
            ))}
          </div>
        </>
      )}

      <p className="muted small" style={{ marginTop: 32 }}>
        Проверка сертификатов по номеру и QR появится на следующем этапе.
      </p>
    </section>
  );
}
