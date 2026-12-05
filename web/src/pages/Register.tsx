import { useState, type FormEvent } from "react";
import { api, errorText, type Me } from "../api";
import { useAuth } from "../auth";
import { Link, navigate } from "../router";

export default function Register() {
  const { setMe } = useAuth();
  const [fullName, setFullName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [password2, setPassword2] = useState("");
  const [consent, setConsent] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    if (password !== password2) {
      setError("Пароли не совпадают");
      return;
    }
    if (!consent) {
      setError("Нужно согласие на обработку персональных данных");
      return;
    }
    setBusy(true);
    try {
      const me = await api<Me>("/api/auth/register", { body: { fullName, email, password, consent } });
      setMe(me);
      navigate("/cabinet");
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="narrow">
      <h1>Регистрация слушателя</h1>
      <form className="card form" onSubmit={submit}>
        <label>
          ФИО полностью
          <input value={fullName} onChange={(e) => setFullName(e.target.value)} placeholder="Ахметова Айгерим Сериковна" required />
          <span className="hint">Так ФИО будет написано в сертификате. Исправить можно в кабинете.</span>
        </label>
        <label>
          Почта
          <input type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
        </label>
        <label>
          Пароль
          <input
            type="password"
            autoComplete="new-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            required
          />
          <span className="hint">Не короче 8 символов, буквы и цифры.</span>
        </label>
        <label>
          Пароль ещё раз
          <input
            type="password"
            autoComplete="new-password"
            value={password2}
            onChange={(e) => setPassword2(e.target.value)}
            required
          />
        </label>
        <label className="checkbox">
          <input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)} />
          <span>
            Даю согласие на <Link to="/consent">обработку персональных данных</Link>
          </span>
        </label>
        {error && <p className="error">{error}</p>}
        <button className="btn" disabled={busy}>
          {busy ? "Регистрирую…" : "Зарегистрироваться"}
        </button>
        <p className="muted small">
          Уже есть аккаунт? <Link to="/login">Войдите</Link>.
        </p>
      </form>
    </section>
  );
}
