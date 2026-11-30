-- INSERT + UPDATE script for TraditionalFairAndFestival
-- Issue: https://github.com/Mteheran/api-colombia/issues/205
--
-- 1. Adds the Bëtscnaté o Día Grande (Carnaval del Perdón), the main celebration of Sibundoy
--    (City id 878, Putumayo). It is celebrated the Monday before Ash Wednesday, so it falls in
--    February or March depending on the year; 'Febrero' is used as the most frequent month.
--    The same tradition is already listed in IntangibleHeritage (id 13) as part of the national
--    Representative List; this row covers it as a festival.
--    Sources: Ley 1550 de 2012; MinCultura Resolución 3471 de 2013.
-- 2. Trims stray whitespace from "Month": 16 rows (ids 143-160) were stored as 'Diciembre '
--    (trailing space) while 2 others used 'Diciembre', so filtering by month split December in two.
--
-- City data proposed in the issue (population, surface, postal code, description) is not part of this script.
-- Idempotent: the INSERT is skipped if id 161 or the name already exists, and the UPDATE only touches
-- rows that still have surrounding whitespace.

BEGIN;

-- 1. Bëtscnaté o Día Grande (Carnaval del Perdón) · Sibundoy (878)
INSERT INTO "TraditionalFairAndFestival" ("Id", "Name", "Description", "Month", "CityId")
SELECT 161,
       'Bëtscnaté o Día Grande (Carnaval del Perdón)',
       'Celebración mayor del pueblo Camëntsá, compartida con el pueblo Inga, que marca su año nuevo. Es el día del perdón, del reencuentro con las familias y del respeto a los mayores; incluye danzas, música, flores como símbolo de perdón y comida compartida en agradecimiento por las cosechas. Declarado patrimonio cultural de la Nación por la Ley 1550 de 2012 e incluido en la Lista Representativa de Patrimonio Cultural Inmaterial (Resolución 3471 de 2013 de MinCultura).',
       'Febrero',
       878
WHERE NOT EXISTS (
    SELECT 1 FROM "TraditionalFairAndFestival"
    WHERE "Id" = 161 OR "Name" = 'Bëtscnaté o Día Grande (Carnaval del Perdón)'
);

-- Keep the Id sequence ahead of the explicit Id so later inserts don't collide.
SELECT setval(
    pg_get_serial_sequence('"TraditionalFairAndFestival"', 'Id'),
    (SELECT MAX("Id") FROM "TraditionalFairAndFestival")
);

-- 2. 'Diciembre ' -> 'Diciembre' (and any other month with surrounding whitespace)
UPDATE "TraditionalFairAndFestival"
SET "Month" = BTRIM("Month")
WHERE "Month" <> BTRIM("Month");

COMMIT;
