CREATE TABLE IF NOT EXISTS public."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;
CREATE TABLE "Clients" (
    "Id" uuid NOT NULL,
    "Name" character varying(120) NOT NULL,
    "Slug" character varying(160) NOT NULL,
    "Industry" character varying(80) NOT NULL,
    "ShortDescription" character varying(280),
    "Description" character varying(2000),
    "LogoUrl" character varying(500),
    "HeroImageUrl" character varying(500),
    "WebsiteUrl" character varying(300),
    "Services" text[] NOT NULL,
    "Technologies" text[] NOT NULL,
    "Featured" boolean NOT NULL,
    "DisplayOrder" integer NOT NULL,
    "IsActive" boolean NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Clients" PRIMARY KEY ("Id")
);

CREATE TABLE "ContactSubmissions" (
    "Id" uuid NOT NULL,
    "Name" character varying(120) NOT NULL,
    "Company" character varying(160),
    "Email" character varying(254) NOT NULL,
    "Phone" character varying(40),
    "Service" character varying(40) NOT NULL,
    "Budget" character varying(40),
    "Message" character varying(4000) NOT NULL,
    "SubmittedAt" timestamp with time zone NOT NULL,
    "EmailSent" boolean NOT NULL,
    "EmailSentAt" timestamp with time zone,
    "Status" character varying(20) NOT NULL,
    "HoneypotHit" boolean NOT NULL,
    "IpHash" character varying(64),
    "UserAgent" character varying(256),
    CONSTRAINT "PK_ContactSubmissions" PRIMARY KEY ("Id")
);

CREATE INDEX "IX_Clients_Featured_DisplayOrder" ON "Clients" ("Featured", "DisplayOrder") WHERE "IsActive" = TRUE;

CREATE INDEX "IX_Clients_Industry" ON "Clients" ("Industry") WHERE "IsActive" = TRUE;

CREATE UNIQUE INDEX "IX_Clients_Slug" ON "Clients" ("Slug");

CREATE INDEX "IX_ContactSubmissions_Status" ON "ContactSubmissions" ("Status");

CREATE INDEX "IX_ContactSubmissions_SubmittedAt" ON "ContactSubmissions" ("SubmittedAt" DESC);

INSERT INTO public."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260913124919_InitialCreate', '10.0.0');

COMMIT;

