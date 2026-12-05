import { useCallback, useEffect, useState } from "react";
import { api, errorText } from "../api";
import { useAuth } from "../auth";
import { certStatusClass, certStatusRu, fmtDateTime, roleRu, type Certificate } from "../format";
import { Link } from "../router";

type Row = { cert: Certificate; waitingFor: string[] };

const filters: [string, string][] = [
  ["", "Все"],
  ["Draft", "Собираются подписи"],
  ["Valid", "Действительные"],
  ["Revoked", "Отозванные"],
  ["Historical", "Исторические"],
];

export default function AdminCertificates() {
  const { me } = useAuth();
  const courseId = new URLSearchParams(window.location.search).get("course");
  const [rows, setRows] = useState<Row[]>([]);
  const [status, setStatus] = useState("");
  const [q, setQ] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [showImport, setShowImport] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      const p = new URLSearchParams({ status, q });
      if (courseId) p.set("courseId", courseId);
      setRows(await api<Row[]>(`/api/admin/certificates?${p}`));
    } catch (e) {
      setError(errorText(e));
    }
  }, [status, q, courseId]);

  useEffect(() => {
    const t = setTimeout(() => void load(), 250);
    return () => clearTimeout(t);
  }, [load]);

  if (!me?.isManager || !me.viaEds)
    return (
      <p>
        Раздел для администратора и генерального директора. <Link to="/login?eds=1">Войдите по ЭЦП</Link>.
      </p>
    );

  const revoke = async (c: Certificate) => {
    const reason = window.prompt(`Отозвать сертификат ${c.number} (${c.fullName})?\nУкажите причину:`);
    if (!reason) return;
    try {
      await api(`/api/admin/certificates/${c.id}/revoke`, { body: { reason } });
      await load();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <section className="wide">
      <div className="row space">
        <h1>Сертификаты</h1>
        <button className="btn btn-secondary" onClick={() => setShowImport((v) => !v)}>
          {showImport ? "Скрыть" : "Добавить исторические"}
        </button>
      </div>
      {courseId && (
        <p className="small">
          Показаны сертификаты одного курса. <Link to="/admin/certificates">Показать все</Link>
        </p>
      )}

      {showImport && <HistoricalImport onDone={load} />}

      <div className="toolbar">
        <div className="chips">
          {filters.map(([k, label]) => (
            <button key={k} className={status === k ? "chip active" : "chip"} onClick={() => setStatus(k)}>
              {label}
            </button>
          ))}
        </div>
        <input placeholder="Поиск: ФИО, номер, курс" value={q} onChange={(e) => setQ(e.target.value)} />
      </div>
      {error && <p className="error">{error}</p>}

      <table className="table">
        <thead>
          <tr>
            <th>Номер</th>
            <th>ФИО</th>
            <th>Курс</th>
            <th>Статус</th>
            <th>Подписи</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {rows.map(({ cert: c, waitingFor }) => (
            <tr key={c.id}>
              <td className="small nowrap">
                {c.hasPrintedNumber ? <Link to={`/verify/${c.number}`}>{c.number}</Link> : <span className="muted">без номера</span>}
              </td>
              <td>
                <b>{c.fullName}</b>
              </td>
              <td className="small">{c.courseTitle}</td>
              <td className="small">
                <span className={certStatusClass[c.status]}>{certStatusRu[c.status]}</span>
                {c.revokeReason && <div className="muted">Причина: {c.revokeReason}</div>}
              </td>
              <td className="small">
                {c.signatures.map((s, i) => (
                  <div key={i}>
                    ✓ {s.signerName} <span className="muted">({roleRu[s.role].toLowerCase()}, {fmtDateTime(s.signedAt)})</span>
                  </div>
                ))}
                {waitingFor.length > 0 && <div className="muted">Ждём: {waitingFor.join(", ")}</div>}
              </td>
              <td className="actions">
                {c.status === "Valid" && (
                  <a href={`/api/certificates/${c.id}/pdf`} target="_blank" rel="noreferrer">
                    PDF
                  </a>
                )}
                {(c.status === "Valid" || c.status === "Historical") && (
                  <button className="link-button danger" onClick={() => revoke(c)}>
                    Отозвать
                  </button>
                )}
              </td>
            </tr>
          ))}
          {rows.length === 0 && (
            <tr>
              <td colSpan={6} className="muted">
                Сертификатов нет. Черновик появляется, когда преподаватель отмечает слушателя «завершил».
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </section>
  );
}

/** Вставка исторических сертификатов из Excel: по строке на сертификат, колонки через «;» или табуляцию */
function HistoricalImport({ onDone }: { onDone: () => void }) {
  const [text, setText] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);

  const toDate = (s: string | undefined) => {
    if (!s) return null;
    const m = s.trim().match(/^(\d{1,2})\.(\d{1,2})\.(\d{4})$/);
    if (m) return `${m[3]}-${m[2].padStart(2, "0")}-${m[1].padStart(2, "0")}`;
    return /^\d{4}-\d{2}-\d{2}$/.test(s.trim()) ? s.trim() : null;
  };

  const submit = async () => {
    setError(null);
    setDone(null);
    const lines = text
      .split(/\r?\n/)
      .map((l) => l.replace(/^\uFEFF/, "").trim())
      .filter(Boolean)
      .filter((l) => !/^(номер|№)\s*[;\t]/i.test(l)); // строка заголовков
    const items = lines.map((l) => {
      const c = l.split(/\t|;/).map((x) => x.trim());
      return {
        number: c[0] || null,
        fullName: c[1],
        courseTitle: c[2],
        hours: Number(c[3]) || 0,
        startDate: toDate(c[4]),
        endDate: toDate(c[5]),
        issueDate: toDate(c[6]),
        language: c[7] || "ru",
      };
    });
    try {
      const r = await api<{ imported: number }>("/api/admin/certificates/historical", { body: { items } });
      setDone(`Добавлено: ${r.imported}`);
      setText("");
      onDone();
    } catch (e) {
      setError(errorText(e));
    }
  };

  return (
    <div className="card form">
      <h2>Исторические сертификаты</h2>
      <p className="muted small">
        Скопируйте строки из Excel и вставьте сюда или загрузите CSV-файл. Колонки по порядку:{" "}
        <b>номер; ФИО; курс; часы; начало; окончание; дата выдачи; язык (kk/ru/en)</b>, остальные колонки не учитываются.
        Даты - ДД.ММ.ГГГГ. Номер сохраняется как в старом реестре. Если номера нет - оставьте пустым: такой сертификат
        проверяют по ФИО.
      </p>
      <input
        type="file"
        accept=".csv,.txt"
        onChange={async (e) => {
          const f = e.target.files?.[0];
          if (f) setText(await f.text());
        }}
      />
      <textarea
        rows={6}
        value={text}
        onChange={(e) => setText(e.target.value)}
        placeholder="DEG-2024-015;Ахметова Айгерим Сериковна;Цифровые инструменты педагога;72;01.03.2024;30.03.2024;01.04.2024;ru"
      />
      {error && <p className="error">{error}</p>}
      {done && <p className="ok-text">{done}</p>}
      <div>
        <button className="btn" onClick={submit} disabled={!text.trim()}>
          Добавить в реестр
        </button>
      </div>
    </div>
  );
}
