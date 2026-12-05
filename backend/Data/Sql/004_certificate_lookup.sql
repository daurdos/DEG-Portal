-- Старый реестр: у части сертификатов нет напечатанного номера - их проверяют по ФИО

ALTER TABLE "Certificates" ADD COLUMN "HasPrintedNumber" boolean NOT NULL DEFAULT true;
ALTER TABLE "Certificates" ADD COLUMN "NameKey" text NULL;

UPDATE "Certificates"
SET "NameKey" = regexp_replace(replace(lower(trim("FullName")), 'ё', 'е'), '\s+', ' ', 'g');

CREATE INDEX "IX_Certificates_NameKey" ON "Certificates" ("NameKey");
