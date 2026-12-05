import { useCallback, useEffect, useState } from "react";
import { api, errorText } from "../api";
import { useAuth } from "../auth";
import { roleRu } from "../format";
import { ncaErrorText, signTexts } from "../ncalayer";
import { Link } from "../router";

type Role = "Teacher" | "Director";
type PendingCourse = { role: Role; courseId: string | null; courseIndex: string | null; courseTitle: string; count: number };
type Draft = { id: string; number: string; fullName: string; dataText: string; signedBy: string[] };
type SignResult = { certificateId: string; ok: boolean; issued?: boolean; number?: string; error?: string };

export default function Sign() {
  const { me } = useAuth();
  const [pending, setPending] = useState<PendingCourse[] | null>(null);
  const [selected, setSelected] = useState<PendingCourse | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setPending(await api<PendingCourse[]>("/api/sign/pending"));
    } catch (e) {
      setError(errorText(e));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  if (!me?.viaEds) {
    return (
      <p>
        Подписание доступно после <Link to="/login?eds=1">входа по ЭЦП</Link>.
      </p>
    );
  }

  if (selected) {
    return (
      <SignCourse
        pc={selected}
        onBack={() => {
          setSelected(null);
          void load();
        }}
      />
    );
  }

  return (
    <section>
      <h1>Подписание сертификатов</h1>
      <p className="muted">
        Здесь сертификаты, которые ждут вашей подписи. Сертификат становится действительным, когда его подпишут все
        преподаватели курса и генеральный директор.
      </p>
      {error && <p className="error">{error}</p>}
      {pending?.length === 0 && <div className="card muted">Сейчас нечего подписывать.</div>}
      <div className="grid-2">
        {pending?.map((p) => (
          <button key={`${p.role}-${p.courseId}`} className="card course-card text-left" onClick={() => setSelected(p)}>
            <div className="muted small">
              {p.courseIndex ?? "-"} · подписываю как: {roleRu[p.role].toLowerCase()}
            </div>
            <h2>{p.courseTitle}</h2>
            <div>
              Ждут подписи: <b>{p.count}</b>
            </div>
          </button>
        ))}
      </div>
    </section>
  );
}

function SignCourse({ pc, onBack }: { pc: PendingCourse; onBack: () => void }) {
  const [drafts, setDrafts] = useState<Draft[]>([]);
  const [checked, setChecked] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [results, setResults] = useState<SignResult[] | null>(null);
  const [preview, setPreview] = useState<Draft | null>(null);

  const load = useCallback(async () => {
    if (!pc.courseId) return;
    const list = await api<Draft[]>(`/api/sign/pending/${pc.courseId}?role=${pc.role}`);
    setDrafts(list);
    setChecked(new Set(list.map((d) => d.id)));
  }, [pc]);

  useEffect(() => {
    load().catch((e) => setError(errorText(e)));
  }, [load]);

  const toggle = (id: string) =>
    setChecked((s) => {
      const n = new Set(s);
      if (n.has(id)) n.delete(id);
      else n.add(id);
      return n;
    });

  const allChecked = drafts.length > 0 && checked.size === drafts.length;

  const sign = async () => {
    const chosen = drafts.filter((d) => checked.has(d.id));
    if (chosen.length === 0) return;
    setError(null);
    setResults(null);
    try {
      setBusy(`Выберите ключ ПОДПИСИ (RSA_… или GOST_…) в окне NCALayer и введите пароль. Документов: ${chosen.length}.`);
      let cmsList: string[];
      try {
        cmsList = await signTexts(chosen.map((d) => d.dataText));
      } catch (e) {
        setError(ncaErrorText(e));
        return;
      }
      setBusy("Проверяю подписи на сервере…");
      const res = await api<SignResult[]>("/api/sign", {
        body: { role: pc.role, items: chosen.map((d, i) => ({ certificateId: d.id, cms: cmsList[i] })) },
      });
      setResults(res);
      await load();
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(null);
    }
  };

  const okCount = results?.filter((r) => r.ok).length ?? 0;
  const issuedCount = results?.filter((r) => r.issued).length ?? 0;
  const failed = results?.filter((r) => !r.ok) ?? [];

  return (
    <section className="wide">
      <p className="small">
        <button className="link-button" onClick={onBack}>
          ← Все курсы
        </button>
      </p>
      <div className="muted">
        {pc.courseIndex} · подписываю как: {roleRu[pc.role].toLowerCase()}
      </div>
      <h1>{pc.courseTitle}</h1>

      {results && (
        <div className={failed.length ? "notice" : "card"}>
          Подписано: <b>{okCount}</b>
          {issuedCount > 0 && (
            <>
              {" "}
              · стали действительными (все подписи собраны): <b>{issuedCount}</b>
            </>
          )}
          {failed.length > 0 && (
            <ul className="small">
              {failed.map((f) => (
                <li key={f.certificateId}>
                  {drafts.find((d) => d.id === f.certificateId)?.fullName ?? f.certificateId}: {f.error}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}

      {error && <p className="error">{error}</p>}
      {busy && <p className="notice">{busy}</p>}

      {drafts.length === 0 ? (
        <div className="card muted">По этому курсу всё подписано.</div>
      ) : (
        <>
          <div className="row space">
            <label className="checkbox-inline">
              <input type="checkbox" checked={allChecked} onChange={() => setChecked(allChecked ? new Set() : new Set(drafts.map((d) => d.id)))} />
              Выбрать все ({drafts.length})
            </label>
            <button className="btn" disabled={!!busy || checked.size === 0} onClick={sign}>
              Подписать выбранные ({checked.size})
            </button>
          </div>
          <table className="table">
            <thead>
              <tr>
                <th></th>
                <th>ФИО</th>
                <th>Номер</th>
                <th>Уже подписали</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {drafts.map((d) => (
                <tr key={d.id}>
                  <td>
                    <input type="checkbox" checked={checked.has(d.id)} onChange={() => toggle(d.id)} />
                  </td>
                  <td>
                    <b>{d.fullName}</b>
                  </td>
                  <td className="small nowrap">{d.number}</td>
                  <td className="small">{d.signedBy.length ? d.signedBy.join(", ") : "-"}</td>
                  <td>
                    <button className="link-button small" onClick={() => setPreview(preview?.id === d.id ? null : d)}>
                      Что подписываю
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {preview && (
            <div className="card">
              <h2>Текст, который подписывается ЭЦП</h2>
              <pre className="code">{JSON.stringify(JSON.parse(preview.dataText), null, 2)}</pre>
            </div>
          )}
          <p className="muted small">Проверьте ФИО перед подписанием: после первой подписи ФИО в сертификате изменить нельзя.</p>
        </>
      )}
    </section>
  );
}
