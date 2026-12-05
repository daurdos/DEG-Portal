FROM eclipse-temurin:21-jdk AS build
WORKDIR /src
COPY lib/ lib/
COPY src/ src/
RUN mkdir -p out && javac -encoding UTF-8 -cp "lib/*" -d out src/*.java

FROM eclipse-temurin:21-jre
WORKDIR /app
COPY lib/ /app/lib/
COPY --from=build /src/out/ /app/classes/
# Маленький сервер: держим Java в узких рамках памяти
ENV JAVA_TOOL_OPTIONS="-Xmx160m -Xss512k -XX:+UseSerialGC -XX:MaxMetaspaceSize=96m -Dfile.encoding=UTF-8"
EXPOSE 8090
USER 1000
ENTRYPOINT ["java", "-cp", "/app/classes:/app/lib/*", "EdsService"]
