import { useEffect, useState } from "react";

type Health = {
  status: "ok" | "degraded";
  backend: boolean;
  db: boolean;
  eds: boolean;
  version: string;
};

type Check = { label: string; ok: boolean | null };

export default function App() {
  const [health, setHealth] = useState<Health | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    fetch("/api/health")
      .then((r) => r.json() as Promise<Health>)
      .then(setHealth)
      .catch(() => setFailed(true));
  }, []);

  const checks: Check[] = [
    { label: "Сайт", ok: true },
    { label: "Сервер приложений", ok: failed ? false : health ? health.backend : null },
    { label: "База данных", ok: failed ? false : health ? health.db : null },
    { label: "Сервис ЭЦП", ok: failed ? false : health ? health.eds : null },
  ];

  return (
    <div className="page">
      <header className="header">
        <div className="logo">
          <span className="logo-mark">DEG</span>
          <span className="logo-sub">Digital experts group</span>
        </div>
      </header>

      <main className="main">
        <h1>Портал Digital Experts Group</h1>
        <p className="lead">
          Регистрация на курсы и сертификаты с подписью ЭЦП. Портал в разработке.
        </p>

        <section className="card">
          <h2>Состояние системы</h2>
          <ul className="checks">
            {checks.map((c) => (
              <li key={c.label}>
                <span className={`dot ${c.ok === null ? "wait" : c.ok ? "ok" : "bad"}`} />
                {c.label}
                <span className="state">
                  {c.ok === null ? "проверяю…" : c.ok ? "работает" : "недоступен"}
                </span>
              </li>
            ))}
          </ul>
          {health && <p className="version">Версия: {health.version}</p>}
        </section>
      </main>

      <footer className="footer">© Digital Experts Group · digitalexgroup.kz</footer>
    </div>
  );
}
