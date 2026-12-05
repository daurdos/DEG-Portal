import com.sun.net.httpserver.HttpServer;

import java.io.IOException;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.nio.charset.StandardCharsets;

/**
 * Сервис ЭЦП (проверка подписей НУЦ РК через KalkanCrypt).
 *
 * Шаг 1: только каркас — отвечает на /health, чтобы проверить
 * весь конвейер выкладки. Проверка подписей (/verify) с KalkanCrypt
 * переносится из Дәрі-Дәрмек на шаге 2.
 */
public class EdsService {
    public static void main(String[] args) throws IOException {
        int port = Integer.parseInt(System.getenv().getOrDefault("PORT", "8090"));
        HttpServer server = HttpServer.create(new InetSocketAddress(port), 0);

        server.createContext("/health", exchange -> {
            byte[] body = "{\"status\":\"ok\",\"kalkan\":false}".getBytes(StandardCharsets.UTF_8);
            exchange.getResponseHeaders().set("Content-Type", "application/json");
            exchange.sendResponseHeaders(200, body.length);
            try (OutputStream os = exchange.getResponseBody()) {
                os.write(body);
            }
        });

        server.start();
        System.out.println("eds-service listening on " + port);
    }
}
