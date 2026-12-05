import { useAuth } from "../auth";
import { Link } from "../router";

export default function Home() {
  const { me } = useAuth();
  return (
    <section>
      <h1>Портал Digital Experts Group</h1>
      <p className="lead">Регистрация на курсы и сертификаты с подписью ЭЦП.</p>

      {me ? (
        <div className="card">
          <p>
            Вы вошли как <b>{me.fullName}</b>.
          </p>
          <Link to="/cabinet" className="btn">
            Личный кабинет
          </Link>
        </div>
      ) : (
        <div className="grid-2">
          <div className="card">
            <h2>Слушателям</h2>
            <p className="muted">Регистрация по почте и паролю. Здесь вы будете записываться на курсы и получать сертификаты.</p>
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

      <p className="muted small" style={{ marginTop: 32 }}>
        Каталог курсов и проверка сертификатов появятся на следующих этапах.
      </p>
    </section>
  );
}
