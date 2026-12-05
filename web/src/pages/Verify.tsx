import { useEffect, useState, type FormEvent } from "react";
import { api, errorText } from "../api";
import { certStatusClass, certStatusRu, fmtDate, fmtDates, fmtDateTime, languageRu, roleRu, type CertificateStatus, type Signature } from "../format";
import { navigate } from "../router";

type VerifyResult = {
  number: string;
  status: CertificateStatus;
  fullName: string;
  courseTitle: string;
  courseIndex: string | null;
  hours: number;
  startDate: string | null;
  endDate: string | null;
  language: string;
  issuedAt: string | null;
  issueDate: string | null;
  revokedAt: string | null;
  revokeReason: string | null;
  signatures: Signature[];
};

export function VerifyForm() {
  const [number, setNumber] = useState("");
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (number.trim()) navigate(`/verify/${encodeURIComponent(number.trim())}`);
  };
  return (
    <section className="narrow">
      <h1>Проверка сертификата</h1>
      <form className="card form" onSubmit={submit}>
        <label>
          Номер сертификата
          <input value={number} onChange={(e) => setNumber(e.target.value)} placeholder="DEG-2027-0001-0017" required />
          <span className="hint">Номер указан в правом верхнем углу сертификата. Можно также отсканировать QR-код.</span>
        </label>
        <button className="btn">Проверить</button>
      </form>
    </section>
  );
}

export function VerifyResultPage({ number }: { number: string }) {
  const [r, setR] = useState<VerifyResult | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api<VerifyResult>(`/api/verify/${encodeURIComponent(number)}`)
      .then(setR)
      .catch((e) => setError(errorText(e)));
  }, [number]);

  if (error)
    return (
      <section className="narrow">
        <h1>Проверка сертификата</h1>
        <div className="verdict bad">
          <b>Сертификат не найден</b>
          <div>
            Номер <code>{number}</code> отсутствует в реестре Digital Experts Group.
          </div>
        </div>
        <VerifyFormInline />
      </section>
    );
  if (!r) return <p className="muted">Проверяю…</p>;

  const allSignaturesValid = r.signatures.length > 0 && r.signatures.every((s) => s.valid);
  const ok = (r.status === "Valid" && allSignaturesValid) || r.status === "Historical";

  return (
    <section className="narrow">
      <h1>Проверка сертификата</h1>
      <div className={`verdict ${r.status === "Revoked" ? "bad" : ok ? "ok" : "bad"}`}>
        {r.status === "Valid" && allSignaturesValid && <b>✓ Сертификат действителен</b>}
        {r.status === "Valid" && !allSignaturesValid && <b>⚠ Подписи сертификата не прошли проверку</b>}
        {r.status === "Revoked" && <b>✗ Сертификат отозван</b>}
        {r.status === "Historical" && <b>✓ Сертификат есть в реестре (выдан до запуска системы, без ЭЦП)</b>}
        {r.status === "Revoked" && (
          <div>
            {fmtDateTime(r.revokedAt)}. Причина: {r.revokeReason}
          </div>
        )}
      </div>

      <div className="card">
        <dl className="props">
          <dt>Номер</dt>
          <dd>{r.number}</dd>
          <dt>Статус</dt>
          <dd>
            <span className={certStatusClass[r.status]}>{certStatusRu[r.status]}</span>
          </dd>
          <dt>Кому выдан</dt>
          <dd>
            <b>{r.fullName}</b>
          </dd>
          <dt>Курс</dt>
          <dd>
            {r.courseTitle}
            {r.courseIndex && <span className="muted"> ({r.courseIndex})</span>}
          </dd>
          <dt>Объём</dt>
          <dd>{r.hours} академических часов</dd>
          <dt>Сроки обучения</dt>
          <dd>{fmtDates(r.startDate, r.endDate)}</dd>
          <dt>Язык</dt>
          <dd>{languageRu[r.language] ?? r.language}</dd>
          <dt>Дата выдачи</dt>
          <dd>{r.issuedAt ? fmtDateTime(r.issuedAt) : r.issueDate ? fmtDate(r.issueDate) : "—"}</dd>
        </dl>
      </div>

      {r.signatures.length > 0 && (
        <div className="card">
          <h2>Подписи ЭЦП</h2>
          {r.signatures.map((s, i) => (
            <div key={i} className="list-row">
              <div>
                <b>{s.signerName}</b>
                <div className="muted small">
                  {roleRu[s.role]}
                  {s.role === "Director" && s.signerOrg && ` · ${s.signerOrg}`}
                  {s.signerBin && ` · БИН ${s.signerBin}`}
                </div>
                <div className="muted small">
                  Подписано {fmtDateTime(s.signedAt)} {s.hasTimestamp ? "(метка времени НУЦ)" : "(время сервера)"}
                </div>
              </div>
              <span className={s.valid ? "badge ok" : "badge bad"}>{s.valid ? "подпись верна" : "подпись не прошла проверку"}</span>
            </div>
          ))}
        </div>
      )}
      <p className="muted small">Проверка выполнена порталом Digital Experts Group по реестру и подписям ЭЦП НУЦ РК.</p>
    </section>
  );
}

function VerifyFormInline() {
  const [number, setNumber] = useState("");
  return (
    <form
      className="card form"
      onSubmit={(e) => {
        e.preventDefault();
        if (number.trim()) navigate(`/verify/${encodeURIComponent(number.trim())}`);
      }}
    >
      <label>
        Проверить другой номер
        <input value={number} onChange={(e) => setNumber(e.target.value)} placeholder="DEG-2027-0001-0017" />
      </label>
      <button className="btn">Проверить</button>
    </form>
  );
}
