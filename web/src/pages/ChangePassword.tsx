import { useState, type FormEvent } from "react";
import { api, errorText, type Me } from "../api";
import { useAuth } from "../auth";
import { Link, navigate } from "../router";

export default function ChangePassword() {
  const { me, setMe } = useAuth();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [next2, setNext2] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (!me) {
    return (
      <p>
        <Link to="/login">Войдите</Link>, чтобы сменить пароль.
      </p>
    );
  }

  const forced = me.mustChangePassword;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    if (next !== next2) {
      setError("Пароли не совпадают");
      return;
    }
    setBusy(true);
    try {
      const updated = await api<Me>("/api/auth/change-password", { body: { currentPassword: current, newPassword: next } });
      setMe(updated);
      navigate("/cabinet");
    } catch (err) {
      setError(errorText(err));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="narrow">
      <h1>Смена пароля</h1>
      {forced && <p className="notice">Вы вошли по временному паролю. Придумайте свой пароль, чтобы продолжить.</p>}
      <form className="card form" onSubmit={submit}>
        {!forced && (
          <label>
            Текущий пароль
            <input type="password" autoComplete="current-password" value={current} onChange={(e) => setCurrent(e.target.value)} required />
          </label>
        )}
        <label>
          Новый пароль
          <input type="password" autoComplete="new-password" value={next} onChange={(e) => setNext(e.target.value)} required />
          <span className="hint">Не короче 8 символов, буквы и цифры.</span>
        </label>
        <label>
          Новый пароль ещё раз
          <input type="password" autoComplete="new-password" value={next2} onChange={(e) => setNext2(e.target.value)} required />
        </label>
        {error && <p className="error">{error}</p>}
        <button className="btn" disabled={busy}>
          {busy ? "Сохраняю…" : "Сохранить пароль"}
        </button>
      </form>
    </section>
  );
}
