-- Шаг 4: сертификаты и подписи ЭЦП

CREATE TABLE "Certificates" (
    "Id"            uuid PRIMARY KEY,
    "Number"        varchar(60) NOT NULL,
    "EnrollmentId"  uuid NULL REFERENCES "Enrollments" ("Id") ON DELETE RESTRICT,
    "CourseId"      uuid NULL REFERENCES "Courses" ("Id") ON DELETE RESTRICT,
    "UserId"        uuid NULL REFERENCES "Users" ("Id") ON DELETE RESTRICT,
    "FullName"      text NOT NULL,
    "CourseTitle"   text NOT NULL,
    "CourseIndex"   varchar(20) NULL,
    "Hours"         integer NOT NULL,
    "StartDate"     date NULL,
    "EndDate"       date NULL,
    "Language"      varchar(2) NOT NULL,
    "Status"        integer NOT NULL,
    "DataText"      text NOT NULL DEFAULT '',
    "IssueDate"     date NULL,
    "CreatedAt"     timestamptz NOT NULL,
    "IssuedAt"      timestamptz NULL,
    "RevokedAt"     timestamptz NULL,
    "RevokeReason"  text NULL
);
CREATE UNIQUE INDEX "IX_Certificates_Number" ON "Certificates" ("Number");
CREATE UNIQUE INDEX "IX_Certificates_EnrollmentId" ON "Certificates" ("EnrollmentId");
CREATE INDEX "IX_Certificates_CourseId" ON "Certificates" ("CourseId");
CREATE INDEX "IX_Certificates_UserId" ON "Certificates" ("UserId");

CREATE TABLE "CertificateSignatures" (
    "Id"             uuid PRIMARY KEY,
    "CertificateId"  uuid NOT NULL REFERENCES "Certificates" ("Id") ON DELETE CASCADE,
    "SignerUserId"   uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE RESTRICT,
    "Role"           integer NOT NULL,
    "SignerName"     text NOT NULL,
    "SignerIin"      varchar(12) NOT NULL,
    "SignerBin"      varchar(12) NULL,
    "SignerOrg"      text NULL,
    "Cms"            text NOT NULL,
    "SignedAt"       timestamptz NOT NULL,
    "HasTimestamp"   boolean NOT NULL,
    "CertSerial"     text NOT NULL,
    "CertNotAfter"   timestamptz NULL,
    "CreatedAt"      timestamptz NOT NULL
);
CREATE UNIQUE INDEX "IX_CertificateSignatures_Cert_Signer_Role" ON "CertificateSignatures" ("CertificateId", "SignerUserId", "Role");
