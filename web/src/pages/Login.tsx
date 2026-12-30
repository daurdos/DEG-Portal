import { useState, type FormEvent } from "react";
import { api, errorText, type Me } from "../api";
import { useAuth } from "../auth";
import { ncaErrorText, signText } from "../ncalayer";
import { Link, navigate } from "../router";

export default function Login() {
  const initialTab = new URLSearchParams(window.location.search).get("eds") ? "eds" : "password";
  const [tab, setTab] = useState<"password" | "eds">(initialTab);

  return (
    <section className="narrow">
      <h1>Вход</h1>
      <div className="tabs">
        <button className={tab === "password" ? "tab active" : "tab"} onClick={() => setTab("password")}>
          Почта и пароль
        </button>
        <button className={tab === "eds" ? "tab active" : "tab"} onClick={() => setTab("eds")}>
          Сотрудник (ЭЦП)
        </button>
      </div>
      {tab === "password" ? <PasswordLogin /> : <EdsLogin />}
    </section>
  );
}

function PasswordLogin() {
  const { setMe } = useAuth();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setBusy(true);
    try {
      const me = await api<Me>("/api/auth/login", { body: { email, password } });
      setMe(me);
      navigate(me.mustChangePassword ? "/change-password" : "/cabinet");
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <form className="card form" onSubmit={submit}>
      <label>
        Почта
        <input type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
      </label>
      <label>
        Пароль
        <input
          type="password"
          autoComplete="current-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          required
        />
      </label>
      {error && <p className="error">{error}</p>}
      <button className="btn" disabled={busy}>
        {busy ? "Вход…" : "Войти"}
      </button>
      <p className="muted small">
        Нет аккаунта? <Link to="/register">Зарегистрируйтесь</Link>. Забыли пароль - напишите администратору, он выдаст
        временный.
      </p>
    </form>
  );
}

function EdsLogin() {
  const { setMe } = useAuth();
  const [consent, setConsent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const login = async () => {
    setError(null);
    try {
      setBusy("Готовлю вход…");
      const { nonce } = await api<{ nonce: string }>("/api/auth/eds/challenge", { method: "POST" });
      setBusy("Выберите ключ в окне NCALayer и введите пароль от ключа…");
      let cms: string;
      try {
        cms = await signText(nonce, true);
      } catch (e) {
        setError(ncaErrorText(e));
        return;
      }
      setBusy("Проверяю подпись…");
      const res = await api<{ user: Me; isNew: boolean }>("/api/auth/eds/login", { body: { nonce, cms, consent } });
      setMe(res.user);
      navigate("/cabinet");
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(null);
    }
  };

  return (
    <div className="card form">
      <p>
        Для входа нужна программа <b>NCALayer</b> на компьютере и ключ ЭЦП НУЦ РК для <b>аутентификации</b> (файл{" "}
        <code>AUTH_…</code>).
      </p>
      <label className="checkbox">
        <input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)} />
        <span>
          Согласен на <Link to="/consent">обработку персональных данных</Link> (нужно при первом входе)
        </span>
      </label>
      {error && <p className="error">{error}</p>}
      {busy && <p className="muted">{busy}</p>}
      <button className="btn" onClick={login} disabled={!!busy}>
        Войти по ЭЦП
      </button>
      <p className="muted small">
        Нет NCALayer? Скачайте его на <a href="https://pki.gov.kz/ncalayer/" target="_blank" rel="noreferrer">pki.gov.kz</a>.
      </p>
    </div>
  );
}
