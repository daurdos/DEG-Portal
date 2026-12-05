-- Шаг 3: курсы, преподаватели курса, запись слушателей

CREATE TABLE "Courses" (
    "Id"              uuid PRIMARY KEY,
    "Index"           varchar(20) NOT NULL,
    "Title"           text NOT NULL,
    "Language"        varchar(2) NOT NULL,
    "Hours"           integer NOT NULL,
    "StartDate"       date NULL,
    "EndDate"         date NULL,
    "Price"           numeric(12,2) NULL,
    "Description"     text NOT NULL DEFAULT '',
    "Syllabus"        text NOT NULL DEFAULT '',
    "Plan"            text NOT NULL DEFAULT '',
    "Schedule"        text NOT NULL DEFAULT '',
    "IsPublished"     boolean NOT NULL DEFAULT false,
    "EnrollmentOpen"  boolean NOT NULL DEFAULT false,
    "CreatedAt"       timestamptz NOT NULL
);
CREATE UNIQUE INDEX "IX_Courses_Index" ON "Courses" ("Index");

CREATE TABLE "CourseTeachers" (
    "CourseId" uuid NOT NULL REFERENCES "Courses" ("Id") ON DELETE CASCADE,
    "UserId"   uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE CASCADE,
    PRIMARY KEY ("CourseId", "UserId")
);
CREATE INDEX "IX_CourseTeachers_UserId" ON "CourseTeachers" ("UserId");

CREATE TABLE "Enrollments" (
    "Id"              uuid PRIMARY KEY,
    "CourseId"        uuid NOT NULL REFERENCES "Courses" ("Id") ON DELETE RESTRICT,
    "UserId"          uuid NOT NULL REFERENCES "Users" ("Id") ON DELETE RESTRICT,
    "Status"          integer NOT NULL DEFAULT 0,
    "IsPaid"          boolean NOT NULL DEFAULT false,
    "CreatedAt"       timestamptz NOT NULL,
    "StatusChangedAt" timestamptz NOT NULL
);
CREATE UNIQUE INDEX "IX_Enrollments_CourseId_UserId" ON "Enrollments" ("CourseId", "UserId");
CREATE INDEX "IX_Enrollments_UserId" ON "Enrollments" ("UserId");
