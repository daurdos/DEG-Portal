-- Шаг 2: пользователи, вход по ЭЦП, журнал действий

CREATE TABLE "Users" (
    "Id"                 uuid PRIMARY KEY,
    "FullName"           text NOT NULL,
    "Email"              text NULL,
    "PasswordHash"       text NULL,
    "MustChangePassword" boolean NOT NULL DEFAULT false,
    "Iin"                varchar(12) NULL,
    "Bin"                varchar(12) NULL,
    "OrganizationName"   text NULL,
    "IsAdmin"            boolean NOT NULL DEFAULT false,
    "IsDirector"         boolean NOT NULL DEFAULT false,
    "TeacherStatus"      integer NOT NULL DEFAULT 0,
    "PdConsentAt"        timestamptz NULL,
    "CreatedAt"          timestamptz NOT NULL,
    "LastLoginAt"        timestamptz NULL
);
CREATE UNIQUE INDEX "IX_Users_Email" ON "Users" ("Email");
CREATE UNIQUE INDEX "IX_Users_Iin" ON "Users" ("Iin");

CREATE TABLE "AuthChallenges" (
    "Id"        uuid PRIMARY KEY,
    "Nonce"     text NOT NULL,
    "ExpiresAt" timestamptz NOT NULL,
    "Used"      boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX "IX_AuthChallenges_Nonce" ON "AuthChallenges" ("Nonce");

CREATE TABLE "AuditLog" (
    "Id"         bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    "At"         timestamptz NOT NULL,
    "ActorId"    uuid NULL,
    "ActorName"  text NULL,
    "Action"     text NOT NULL,
    "TargetType" text NULL,
    "TargetId"   text NULL,
    "Details"    text NULL,
    "Ip"         text NULL
);
CREATE INDEX "IX_AuditLog_At" ON "AuditLog" ("At" DESC);
