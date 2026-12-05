import { useEffect } from "react";
import { AuthProvider, useAuth } from "./auth";
import { Link, navigate, usePath } from "./router";
import Home from "./pages/Home";
import Login from "./pages/Login";
import Register from "./pages/Register";
import Cabinet from "./pages/Cabinet";
import ChangePassword from "./pages/ChangePassword";
import AdminUsers from "./pages/AdminUsers";
import AdminAudit from "./pages/AdminAudit";
import Status from "./pages/Status";
import Consent from "./pages/Consent";
import Courses from "./pages/Courses";
import CourseDetails from "./pages/CourseDetails";
import { TeachCourse, TeachList } from "./pages/Teach";
import { AdminCourseEdit, AdminCourseList } from "./pages/AdminCourses";
import AdminCertificates from "./pages/AdminCertificates";
import Sign from "./pages/Sign";
import { VerifyForm, VerifyResultPage } from "./pages/Verify";

export default function App() {
  return (
    <AuthProvider>
      <Shell />
    </AuthProvider>
  );
}

function Shell() {
  const path = usePath();
  const { me, loading, logout } = useAuth();

  // Пароль выдан админом - сначала сменить
  useEffect(() => {
    if (me?.mustChangePassword && path !== "/change-password") navigate("/change-password", true);
  }, [me, path]);

  const isAdmin = !!me?.isManager && me.viaEds; // админ или ген. директор
  const isTeacher = !!me?.viaEds && me.teacherStatus === "Approved";
  const canSign = isTeacher || (!!me?.viaEds && me.isDirector);

  return (
    <div className="page">
      <header className="header">
        <Link to="/" className="logo">
          <span className="logo-mark">DEG</span>
          <span className="logo-sub">Digital experts group</span>
        </Link>
        <nav className="nav">
          <Link to="/courses">Курсы</Link>
          <Link to="/verify">Проверить сертификат</Link>
          {isTeacher && <Link to="/teach">Преподаю</Link>}
          {canSign && <Link to="/sign">Подписание</Link>}
          {isAdmin && (
            <>
              <Link to="/admin/courses">Курсы (админ)</Link>
              <Link to="/admin/certificates">Сертификаты</Link>
              <Link to="/admin/users">Пользователи</Link>
              <Link to="/admin/audit">Журнал</Link>
            </>
          )}
          {!loading && me && (
            <>
              <Link to="/cabinet" className="nav-user">
                {me.fullName}
              </Link>
              <button
                className="link-button"
                onClick={async () => {
                  await logout();
                  navigate("/");
                }}
              >
                Выйти
              </button>
            </>
          )}
          {!loading && !me && (
            <>
              <Link to="/login">Войти</Link>
              <Link to="/register" className="btn btn-small">
                Регистрация
              </Link>
            </>
          )}
        </nav>
      </header>

      <main className="main">{loading ? <p className="muted">Загрузка…</p> : <Route path={path} />}</main>

      <footer className="footer">
        © Digital Experts Group · digitalexgroup.kz · <Link to="/consent">Обработка персональных данных</Link> ·{" "}
        <Link to="/status">Состояние системы</Link>
      </footer>
    </div>
  );
}

function Route({ path }: { path: string }) {
  const m = (re: RegExp) => path.match(re)?.[1] ?? null;
  const courseId = m(/^\/courses\/([0-9a-f-]{36})$/);
  if (courseId) return <CourseDetails id={courseId} />;
  const teachId = m(/^\/teach\/([0-9a-f-]{36})$/);
  if (teachId) return <TeachCourse id={teachId} />;
  const verifyNumber = m(/^\/verify\/(.+)$/);
  if (verifyNumber) return <VerifyResultPage key={verifyNumber} number={decodeURIComponent(verifyNumber)} />;
  const adminCourseId = m(/^\/admin\/courses\/([0-9a-f-]{36})$/);
  if (adminCourseId) return <AdminCourseEdit key={adminCourseId} id={adminCourseId} />;

  switch (path) {
    case "/courses":
      return <Courses />;
    case "/verify":
      return <VerifyForm />;
    case "/sign":
      return <Sign />;
    case "/admin/certificates":
      return <AdminCertificates />;
    case "/teach":
      return <TeachList />;
    case "/admin/courses":
      return <AdminCourseList />;
    case "/admin/courses/new":
      return <AdminCourseEdit key="new" id={null} />;
    case "/":
      return <Home />;
    case "/login":
      return <Login />;
    case "/register":
      return <Register />;
    case "/cabinet":
      return <Cabinet />;
    case "/change-password":
      return <ChangePassword />;
    case "/admin/users":
      return <AdminUsers />;
    case "/admin/audit":
      return <AdminAudit />;
    case "/status":
      return <Status />;
    case "/consent":
      return <Consent />;
    default:
      return (
        <section>
          <h1>Страница не найдена</h1>
          <p>
            <Link to="/">На главную</Link>
          </p>
        </section>
      );
  }
}
