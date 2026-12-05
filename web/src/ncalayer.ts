// Подпись через NCALayer (программа НУЦ РК на компьютере пользователя).
// Ключ не покидает компьютер: браузер передаёт NCALayer данные, получает обратно подпись CMS.

const NCALAYER_URL = "wss://127.0.0.1:13579/";
const OID_CLIENT_AUTH = "1.3.6.1.5.5.7.3.2";

export class NcaLayerError extends Error {}

function toBase64(text: string): string {
  const bytes = new TextEncoder().encode(text);
  let bin = "";
  bytes.forEach((b) => (bin += String.fromCharCode(b)));
  return btoa(bin);
}

/** Отправить один запрос в NCALayer и дождаться ответа. */
function call(request: object, timeoutMs = 180_000): Promise<Record<string, unknown>> {
  return new Promise((resolve, reject) => {
    let ws: WebSocket;
    try {
      ws = new WebSocket(NCALAYER_URL);
    } catch {
      reject(new NcaLayerError("NCALAYER_NOT_RUNNING"));
      return;
    }
    let done = false;
    const finish = (fn: () => void) => {
      if (done) return;
      done = true;
      clearTimeout(timer);
      fn();
      ws.close();
    };
    const timer = setTimeout(() => finish(() => reject(new NcaLayerError("Время ожидания NCALayer истекло"))), timeoutMs);

    ws.onopen = () => ws.send(JSON.stringify(request));
    ws.onerror = () => finish(() => reject(new NcaLayerError("NCALAYER_NOT_RUNNING")));
    ws.onclose = () => finish(() => reject(new NcaLayerError("NCALAYER_NOT_RUNNING")));
    ws.onmessage = (event) => {
      let msg: Record<string, unknown>;
      try {
        msg = JSON.parse(String(event.data)) as Record<string, unknown>;
      } catch {
        return;
      }
      // Приветствие NCALayer с номером версии — пропускаем
      const result = msg["result"] as Record<string, unknown> | undefined;
      if (result && typeof result === "object" && "version" in result && Object.keys(msg).length === 1) return;
      finish(() => resolve(msg));
    };
  });
}

/** Новый модуль NCALayer (kz.gov.pki.knca.basics). */
async function signBasics(base64: string, auth: boolean): Promise<string> {
  const resp = await call({
    module: "kz.gov.pki.knca.basics",
    method: "sign",
    args: {
      allowedStorages: null,
      format: "cms",
      data: base64,
      signingParams: { decode: true, encapsulate: true, digested: false },
      signerParams: { extKeyUsageOids: auth ? [OID_CLIENT_AUTH] : [], chain: [] },
      locale: "ru",
    },
  });
  if (resp["status"] === true) {
    const body = resp["body"] as { result?: unknown } | undefined;
    const r = body?.result;
    const cms = Array.isArray(r) ? r[0] : r;
    if (typeof cms === "string" && cms.length > 0) return cms;
    throw new NcaLayerError("CANCELLED");
  }
  const code = String(resp["code"] ?? "");
  if (code === "500" && String(resp["details"] ?? resp["message"] ?? "").includes("canceled")) throw new NcaLayerError("CANCELLED");
  throw new NcaLayerError(`BASICS_FAILED:${code}:${String(resp["details"] ?? resp["message"] ?? "")}`);
}

/** Старый модуль (kz.gov.pki.knca.commonUtils) — на случай старой версии NCALayer. */
async function signCommonUtils(base64: string, auth: boolean): Promise<string> {
  const resp = await call({
    module: "kz.gov.pki.knca.commonUtils",
    method: "createCAdESFromBase64",
    args: ["PKCS12", auth ? "AUTHENTICATION" : "SIGNATURE", base64, true],
  });
  if (String(resp["code"]) === "200" && typeof resp["responseObject"] === "string") return resp["responseObject"];
  const message = String(resp["message"] ?? "");
  if (message.toLowerCase().includes("action.canceled")) throw new NcaLayerError("CANCELLED");
  throw new NcaLayerError(message || "Ошибка NCALayer");
}

/** Подписать текст ключом ЭЦП. auth=true — ключ аутентификации (для входа). Возвращает CMS (base64). */
export async function signText(text: string, auth: boolean): Promise<string> {
  const b64 = toBase64(text);
  try {
    return await signBasics(b64, auth);
  } catch (e) {
    if (e instanceof NcaLayerError && e.message.startsWith("BASICS_FAILED")) return signCommonUtils(b64, auth);
    throw e;
  }
}

export function ncaErrorText(e: unknown): string {
  if (e instanceof NcaLayerError) {
    if (e.message === "NCALAYER_NOT_RUNNING")
      return "Не удалось подключиться к NCALayer. Проверьте, что NCALayer запущен. Если запущен — откройте в этом браузере https://127.0.0.1:13579, нажмите «Дополнительные» → «Перейти на сайт» и попробуйте снова.";
    if (e.message === "CANCELLED") return "Подпись отменена.";
    if (e.message.startsWith("BASICS_FAILED")) return "NCALayer вернул ошибку. Обновите NCALayer до последней версии.";
    return e.message;
  }
  return e instanceof Error ? e.message : "Ошибка NCALayer";
}

/**
 * Подписать пачку текстов ключом ПОДПИСИ (не AUTH) с меткой времени НУЦ.
 * Новый NCALayer подписывает всё за одно действие (один ввод пароля).
 * Старый — по одному (пароль спросит для каждого документа).
 */
export async function signTexts(texts: string[]): Promise<string[]> {
  const data = texts.map(toBase64);
  try {
    const resp = await call({
      module: "kz.gov.pki.knca.basics",
      method: "sign",
      args: {
        allowedStorages: null,
        format: "cms",
        data,
        signingParams: { decode: true, encapsulate: true, digested: false, tsaProfile: {} },
        signerParams: { extKeyUsageOids: [], chain: [] },
        locale: "ru",
      },
    });
    if (resp["status"] === true) {
      const body = resp["body"] as { result?: unknown } | undefined;
      const r = body?.result;
      const list = Array.isArray(r) ? r : [r];
      if (list.length === texts.length && list.every((x) => typeof x === "string" && x.length > 0)) return list as string[];
      throw new NcaLayerError("CANCELLED");
    }
    const details = String(resp["details"] ?? resp["message"] ?? "");
    if (details.includes("canceled")) throw new NcaLayerError("CANCELLED");
    throw new NcaLayerError(`BASICS_FAILED:${String(resp["code"] ?? "")}:${details}`);
  } catch (e) {
    if (!(e instanceof NcaLayerError && e.message.startsWith("BASICS_FAILED"))) throw e;
  }
  // Старый модуль: по одному документу
  const out: string[] = [];
  for (const b64 of data) {
    const resp = await call({
      module: "kz.gov.pki.knca.commonUtils",
      method: "createCAdESFromBase64",
      args: ["PKCS12", "SIGNATURE", b64, true],
    });
    if (String(resp["code"]) === "200" && typeof resp["responseObject"] === "string") out.push(resp["responseObject"]);
    else {
      const message = String(resp["message"] ?? "");
      throw new NcaLayerError(message.toLowerCase().includes("action.canceled") ? "CANCELLED" : message || "Ошибка NCALayer");
    }
  }
  return out;
}
