import { useEffect, useState } from "react";

type Health = { status: "ok" | "degraded"; backend: boolean; db: boolean; eds: boolean; version: string };

export default function Status() {
  const [health, setHealth] = useState<Health | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    fetch("/api/health")
      .then((r) => r.json() as Promise<Health>)
      .then(setHealth)
      .catch(() => setFailed(true));
  }, []);

  const checks: [string, boolean | null][] = [
    ["Сайт", true],
    ["Сервер приложений", failed ? false : health ? health.backend : null],
    ["База данных", failed ? false : health ? health.db : null],
    ["Сервис ЭЦП", failed ? false : health ? health.eds : null],
  ];

  return (
    <section className="narrow">
      <h1>Состояние системы</h1>
      <div className="card">
        <ul className="checks">
          {checks.map(([label, ok]) => (
            <li key={label}>
              <span className={`dot ${ok === null ? "wait" : ok ? "ok" : "bad"}`} />
              {label}
              <span className="state">{ok === null ? "проверяю…" : ok ? "работает" : "недоступен"}</span>
            </li>
          ))}
        </ul>
        {health && <p className="muted small">Версия: {health.version.slice(0, 7)}</p>}
      </div>
    </section>
  );
}
