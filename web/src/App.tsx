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

  // Пароль выдан админом — сначала сменить
  useEffect(() => {
    if (me?.mustChangePassword && path !== "/change-password") navigate("/change-password", true);
  }, [me, path]);

  const isAdmin = !!me?.isAdmin && me.viaEds;

  return (
    <div className="page">
      <header className="header">
        <Link to="/" className="logo">
          <span className="logo-mark">DEG</span>
          <span className="logo-sub">Digital experts group</span>
        </Link>
        <nav className="nav">
          {isAdmin && (
            <>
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
  switch (path) {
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
