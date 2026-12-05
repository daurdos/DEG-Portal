import com.sun.net.httpserver.HttpExchange;
import com.sun.net.httpserver.HttpServer;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.Provider;
import java.security.cert.CertificateExpiredException;
import java.security.cert.CertificateNotYetValidException;
import java.security.cert.X509Certificate;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Base64;
import java.util.Collections;
import java.util.Enumeration;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.Executors;

import kz.gov.pki.kalkan.jce.provider.cms.CMSProcessable;
import kz.gov.pki.kalkan.jce.provider.cms.CMSSignedData;
import kz.gov.pki.kalkan.ocsp.CertificateStatus;
import kz.gov.pki.provider.utils.CMSUtil;
import kz.gov.pki.provider.utils.KeyStoreUtil;
import kz.gov.pki.provider.utils.OCSPUtil;
import kz.gov.pki.provider.utils.PKIXUtil;
import kz.gov.pki.provider.utils.ProviderUtil;
import kz.gov.pki.provider.utils.X509Util;
import kz.gov.pki.reference.KNCAServiceRequestMethod;
import kz.gov.pki.reference.KalkanHashAlgorithm;

/**
 * Сервис проверки ЭЦП НУЦ РК (KalkanCrypt). Ключи пользователей сюда не попадают -
 * подписи делаются в браузере через NCALayer, здесь только проверка.
 *
 * GET  /health → {"status":"ok","kalkan":true,"testMode":false}
 * POST /verify  {"cms":base64,"data":base64,"purpose":"auth"|"sign"|"recheck"}
 *      auth    - вход: ключ аутентификации, срок, цепочка, OCSP
 *      sign    - подписание документа: ключ подписи (nonRepudiation), срок, цепочка, OCSP
 *      recheck - повторная проверка ранее принятой подписи (страница проверки сертификата):
 *                подпись и цепочка, срок и OCSP не проверяются (ключ мог истечь позже)
 *      → {"valid":true,"iin":"…","fullName":"…","bin":"…","organizationName":"…",
 *         "notAfter":"…","serial":"…","error":null}
 *
 * Проверяется: подпись и что подписаны именно эти данные; срок сертификата;
 * назначение ключа (для входа - AUTH); цепочка до корня НУЦ; статус по OCSP.
 *
 * Переменные окружения:
 *   EDS_TEST_MODE=true  - доверять тестовому НУЦ (cacerts_test.jks), OCSP не проверять
 *   EDS_OCSP_URL        - адрес OCSP (по умолчанию http://ocsp.pki.gov.kz)
 */
public class EdsService {
    static final String OID_CLIENT_AUTH = "1.3.6.1.5.5.7.3.2";
    static final String OID_CN = "2.5.4.3", OID_SERIAL = "2.5.4.5", OID_GIVEN = "2.5.4.42",
            OID_O = "2.5.4.10", OID_OU = "2.5.4.11";

    static Provider P;
    static List<X509Certificate> CA;
    static boolean TEST_MODE;
    static String OCSP_URL;

    public static void main(String[] args) throws Exception {
        TEST_MODE = "true".equalsIgnoreCase(System.getenv("EDS_TEST_MODE"));
        OCSP_URL = System.getenv().getOrDefault("EDS_OCSP_URL", "http://ocsp.pki.gov.kz");
        P = ProviderUtil.loadKalkanProvider();
        CA = TEST_MODE ? loadJks("/cacerts_test.jks") : KeyStoreUtil.getDefaultCACerts();
        System.out.println("eds-service: KalkanCrypt loaded, CA certs: " + CA.size() + ", testMode=" + TEST_MODE);

        int port = Integer.parseInt(System.getenv().getOrDefault("PORT", "8090"));
        HttpServer server = HttpServer.create(new InetSocketAddress(port), 0);
        server.setExecutor(Executors.newFixedThreadPool(4));

        server.createContext("/health", ex -> {
            Map<String, Object> r = new LinkedHashMap<>();
            r.put("status", "ok");
            r.put("kalkan", P != null);
            r.put("testMode", TEST_MODE);
            r.put("caCerts", CA.size());
            send(ex, 200, r);
        });

        server.createContext("/verify", ex -> {
            if (!"POST".equals(ex.getRequestMethod())) { send(ex, 405, err("POST only")); return; }
            Map<String, Object> result;
            try {
                @SuppressWarnings("unchecked")
                Map<String, Object> req = (Map<String, Object>) Json.parse(readBody(ex));
                result = verify(str(req.get("cms")), str(req.get("data")), str(req.get("purpose")));
            } catch (Throwable t) {
                t.printStackTrace();
                result = err("Не удалось проверить подпись");
            }
            send(ex, 200, result);
        });

        server.start();
        System.out.println("eds-service listening on " + port);
    }

    static Map<String, Object> verify(String cmsB64, String dataB64, String purpose) throws Exception {
        if (cmsB64.isEmpty() || dataB64.isEmpty()) return err("Нет подписи или данных");
        byte[] cms = decodeB64(cmsB64);
        byte[] data = decodeB64(dataB64);

        // 1. Подпись и подписанные данные
        CMSSignedData sd;
        try {
            sd = CMSUtil.parseAsCMS(cms);
            CMSProcessable content = sd.getSignedContent();
            if (content != null && content.getContent() instanceof byte[] embedded) {
                if (!Arrays.equals(embedded, data)) return err("Подписаны не те данные");
                CMSUtil.verifyCMS(cms, P);
            } else {
                CMSUtil.verifyCMS(data, cms, P);
            }
        } catch (Exception e) {
            return err("Подпись недействительна");
        }

        List<X509Certificate> signers = CMSUtil.getSignerCertificates(sd, P);
        if (signers == null || signers.size() != 1) return err("Ожидалась одна подпись");
        X509Certificate cert = signers.get(0);

        boolean recheck = "recheck".equals(purpose);

        // Метка времени (если NCALayer её добавил)
        java.util.Date tsTime = null;
        try {
            List<kz.gov.pki.kalkan.jce.provider.cms.SignerInformation> infos = CMSUtil.getSignerInformations(sd);
            if (infos != null && !infos.isEmpty()) {
                kz.gov.pki.kalkan.tsp.TimeStampToken tst = CMSUtil.getTimestampToken(infos.get(0), P);
                if (tst != null) tsTime = tst.getTimeStampInfo().getGenTime();
            }
        } catch (Exception e) {
            tsTime = null;
        }

        // 2. Срок действия
        if (!recheck) try {
            cert.checkValidity();
        } catch (CertificateExpiredException e) {
            return err("Срок действия сертификата ЭЦП истёк");
        } catch (CertificateNotYetValidException e) {
            return err("Сертификат ЭЦП ещё не действует");
        }

        // 3. Назначение ключа.
        // Для входа подходит любой ключ человека (подписывается случайная одноразовая строка).
        // Для документов не принимаем «чистый» ключ аутентификации: с clientAuth и без nonRepudiation.
        boolean[] ku = cert.getKeyUsage();
        boolean nonRepudiation = ku != null && ku.length > 1 && ku[1];
        boolean clientAuth = X509Util.containsExtKeyUsage(cert, OID_CLIENT_AUTH);
        System.out.println("eds verify: purpose=" + purpose + " nonRepudiation=" + nonRepudiation
                + " clientAuth=" + clientAuth + " eku=" + safeEku(cert));
        if ("sign".equals(purpose) && clientAuth && !nonRepudiation)
            return err("Для подписания выберите ключ подписи (RSA_… или GOST_…), а не AUTH_…");

        // 4. Цепочка до корневого сертификата НУЦ
        X509Certificate issuer;
        try {
            PKIXUtil pkix = new PKIXUtil(cert, CA);
            if (recheck) pkix = pkix.allowExpired().withDate(tsTime != null ? tsTime : cert.getNotBefore());
            pkix.validate();
            issuer = findIssuer(cert, pkix.getCertificateChain());
            if (issuer == null) issuer = findIssuer(cert, CA);
            if (issuer == null) return err("Не найден удостоверяющий центр сертификата");
        } catch (Exception e) {
            return err(TEST_MODE ? "Сертификат выдан не тестовым НУЦ РК" : "Сертификат выдан не НУЦ РК");
        }

        // 5. Отозван ли сертификат (OCSP НУЦ)
        if (!TEST_MODE && !recheck) {
            try {
                CertificateStatus st = OCSPUtil.verify(cert, issuer, new URL(OCSP_URL),
                        KalkanHashAlgorithm.HASH_SHA256, KNCAServiceRequestMethod.POST, true, P);
                if (st != CertificateStatus.GOOD) return err("Сертификат ЭЦП отозван");
            } catch (Exception e) {
                System.err.println("OCSP error: " + e);
                return err("Не удалось проверить статус сертификата в НУЦ, попробуйте позже");
            }
        }

        // 6. Данные владельца
        Map<String, String> rdn = X509Util.getRDNMap(X509Util.getSubjectDN(cert));
        String serial = rdn.getOrDefault(OID_SERIAL, "");
        String iin = serial.startsWith("IIN") ? serial.substring(3) : null;
        if (iin == null || !iin.matches("\\d{12}")) return err("В сертификате нет ИИН");
        String ou = rdn.getOrDefault(OID_OU, "");
        String bin = ou.startsWith("BIN") ? ou.substring(3) : null;
        String fullName = titleCase((rdn.getOrDefault(OID_CN, "") + " " + rdn.getOrDefault(OID_GIVEN, "")).trim());

        Map<String, Object> r = new LinkedHashMap<>();
        r.put("valid", true);
        r.put("iin", iin);
        r.put("fullName", fullName);
        r.put("bin", bin);
        r.put("organizationName", bin == null ? null : rdn.get(OID_O));
        r.put("notAfter", cert.getNotAfter().toInstant().toString());
        r.put("serial", cert.getSerialNumber().toString(16));
        r.put("signedAt", tsTime == null ? null : tsTime.toInstant().toString());
        r.put("hasTimestamp", tsTime != null);
        r.put("error", null);
        return r;
    }

    /** Base64 в любом виде: PEM («-----BEGIN CMS-----»), с переносами строк, url-safe. */
    static byte[] decodeB64(String s) {
        String body = s.replaceAll("-----(BEGIN|END)[^-]*-----", "").replaceAll("\\s", "");
        if (body.indexOf('-') >= 0 || body.indexOf('_') >= 0) return Base64.getUrlDecoder().decode(body);
        return Base64.getDecoder().decode(body);
    }

    static String safeEku(X509Certificate c) {
        try { return String.valueOf(c.getExtendedKeyUsage()); } catch (Exception e) { return "?"; }
    }

    static X509Certificate findIssuer(X509Certificate cert, List<X509Certificate> candidates) {
        if (candidates == null) return null;
        for (X509Certificate c : candidates) {
            if (c != cert && c.getSubjectX500Principal().equals(cert.getIssuerX500Principal())) return c;
        }
        return null;
    }

    static List<X509Certificate> loadJks(String resource) throws Exception {
        KeyStore ks = KeyStore.getInstance("JKS", "KALKAN");
        try (InputStream in = PKIXUtil.class.getResourceAsStream(resource)) {
            ks.load(in, "knca".toCharArray());
        }
        List<X509Certificate> out = new ArrayList<>();
        for (Enumeration<String> a = ks.aliases(); a.hasMoreElements(); ) {
            out.add((X509Certificate) ks.getCertificate(a.nextElement()));
        }
        return Collections.unmodifiableList(out);
    }

    /** «АХМЕТОВА АЙГЕРИМ СЕРИКОВНА» → «Ахметова Айгерим Сериковна» */
    static String titleCase(String s) {
        StringBuilder sb = new StringBuilder();
        boolean up = true;
        for (char ch : s.toLowerCase(new Locale("ru")).toCharArray()) {
            sb.append(up ? Character.toUpperCase(ch) : ch);
            up = ch == ' ' || ch == '-';
        }
        return sb.toString();
    }

    static Map<String, Object> err(String message) {
        Map<String, Object> r = new LinkedHashMap<>();
        r.put("valid", false);
        r.put("error", message);
        return r;
    }

    static String readBody(HttpExchange ex) throws IOException {
        try (InputStream in = ex.getRequestBody()) {
            ByteArrayOutputStream bo = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n, total = 0;
            while ((n = in.read(buf)) > 0) {
                total += n;
                if (total > 2_000_000) throw new IOException("body too large");
                bo.write(buf, 0, n);
            }
            return bo.toString(StandardCharsets.UTF_8);
        }
    }

    static void send(HttpExchange ex, int code, Map<String, Object> body) throws IOException {
        byte[] b = Json.write(body).getBytes(StandardCharsets.UTF_8);
        ex.getResponseHeaders().set("Content-Type", "application/json; charset=utf-8");
        ex.sendResponseHeaders(code, b.length);
        try (OutputStream os = ex.getResponseBody()) { os.write(b); }
    }

    static String str(Object o) { return o == null ? "" : String.valueOf(o); }

    /* ---------- минимальный JSON (из Дәрі-Дәрмек EDSEngine) ---------- */
    static class Json {
        static String write(Map<String, Object> m) {
            StringBuilder sb = new StringBuilder("{");
            boolean first = true;
            for (Map.Entry<String, Object> e : m.entrySet()) {
                if (!first) sb.append(',');
                first = false;
                sb.append('"').append(esc(e.getKey())).append("\":");
                Object v = e.getValue();
                if (v == null) sb.append("null");
                else if (v instanceof Boolean || v instanceof Number) sb.append(v);
                else sb.append('"').append(esc(String.valueOf(v))).append('"');
            }
            return sb.append('}').toString();
        }

        static String esc(String s) {
            StringBuilder sb = new StringBuilder();
            for (char c : s.toCharArray()) {
                switch (c) {
                    case '"': sb.append("\\\""); break;
                    case '\\': sb.append("\\\\"); break;
                    case '\n': sb.append("\\n"); break;
                    case '\r': sb.append("\\r"); break;
                    case '\t': sb.append("\\t"); break;
                    default:
                        if (c < 0x20) sb.append(String.format("\\u%04x", (int) c));
                        else sb.append(c);
                }
            }
            return sb.toString();
        }

        static Object parse(String s) { return new P(s).value(); }

        static class P {
            final String s;
            int i;
            P(String s) { this.s = s; }
            void ws() { while (i < s.length() && Character.isWhitespace(s.charAt(i))) i++; }
            Object value() {
                ws();
                if (i >= s.length()) throw new RuntimeException("eof");
                char c = s.charAt(i);
                if (c == '{') return obj();
                if (c == '[') return arr();
                if (c == '"') return str();
                if (c == 't') { expect("true"); return Boolean.TRUE; }
                if (c == 'f') { expect("false"); return Boolean.FALSE; }
                if (c == 'n') { expect("null"); return null; }
                return num();
            }
            void expect(String w) {
                if (!s.startsWith(w, i)) throw new RuntimeException("bad literal at " + i);
                i += w.length();
            }
            Map<String, Object> obj() {
                Map<String, Object> m = new LinkedHashMap<>();
                i++;
                ws();
                if (i < s.length() && s.charAt(i) == '}') { i++; return m; }
                while (true) {
                    ws();
                    String k = str();
                    ws();
                    if (s.charAt(i) != ':') throw new RuntimeException("expected :");
                    i++;
                    m.put(k, value());
                    ws();
                    char c = s.charAt(i);
                    if (c == ',') { i++; continue; }
                    if (c == '}') { i++; return m; }
                    throw new RuntimeException("expected , or }");
                }
            }
            List<Object> arr() {
                List<Object> a = new ArrayList<>();
                i++;
                ws();
                if (i < s.length() && s.charAt(i) == ']') { i++; return a; }
                while (true) {
                    a.add(value());
                    ws();
                    char c = s.charAt(i);
                    if (c == ',') { i++; continue; }
                    if (c == ']') { i++; return a; }
                    throw new RuntimeException("expected , or ]");
                }
            }
            String str() {
                if (s.charAt(i) != '"') throw new RuntimeException("expected string");
                i++;
                StringBuilder sb = new StringBuilder();
                while (true) {
                    char c = s.charAt(i++);
                    if (c == '"') return sb.toString();
                    if (c == '\\') {
                        char e = s.charAt(i++);
                        switch (e) {
                            case '"': sb.append('"'); break;
                            case '\\': sb.append('\\'); break;
                            case '/': sb.append('/'); break;
                            case 'n': sb.append('\n'); break;
                            case 'r': sb.append('\r'); break;
                            case 't': sb.append('\t'); break;
                            case 'b': sb.append('\b'); break;
                            case 'f': sb.append('\f'); break;
                            case 'u': sb.append((char) Integer.parseInt(s.substring(i, i + 4), 16)); i += 4; break;
                            default: throw new RuntimeException("bad escape");
                        }
                    } else sb.append(c);
                }
            }
            Object num() {
                int st = i;
                while (i < s.length() && "+-.eE0123456789".indexOf(s.charAt(i)) >= 0) i++;
                String t = s.substring(st, i);
                return (t.contains(".") || t.contains("e") || t.contains("E")) ? (Object) Double.parseDouble(t) : (Object) Long.parseLong(t);
            }
        }
    }
}
