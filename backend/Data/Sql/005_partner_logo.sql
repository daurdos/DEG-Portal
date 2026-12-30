-- Сертификаты совместных курсов: логотип партнёра и английское название курса

ALTER TABLE "Courses" ADD COLUMN "PartnerLogo" varchar(20) NULL;
ALTER TABLE "Courses" ADD COLUMN "TitleEn" text NULL;

-- Курсы, которые проводятся вместе с University of Ruse "Angel Kanchev"
UPDATE "Courses" SET "PartnerLogo" = 'ruse', "TitleEn" = 'Cybersecurity for Business' WHERE "Index" = 'DEG-2026-0003';
UPDATE "Courses" SET "PartnerLogo" = 'ruse', "TitleEn" = 'AI and Data Literacy' WHERE "Index" = 'DEG-2026-0004';
