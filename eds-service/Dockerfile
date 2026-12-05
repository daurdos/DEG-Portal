FROM eclipse-temurin:21-jdk AS build
WORKDIR /src
COPY src/ src/
RUN mkdir -p out && javac -d out src/*.java

FROM eclipse-temurin:21-jre
WORKDIR /app
COPY --from=build /src/out/ /app/classes/
# Маленький сервер: держим Java в узких рамках памяти
ENV JAVA_TOOL_OPTIONS="-Xmx160m -Xss512k -XX:+UseSerialGC -XX:MaxMetaspaceSize=96m"
EXPOSE 8090
USER 1000
ENTRYPOINT ["java", "-cp", "/app/classes", "EdsService"]
