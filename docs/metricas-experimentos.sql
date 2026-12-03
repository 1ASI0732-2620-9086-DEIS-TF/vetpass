-- =============================================================================
-- VetPass · Consultas de las métricas de los experimentos (secciones 8.2.2 y 8.4)
--
-- Cada consulta es independiente: se copia sola en el SQL Editor de Supabase y
-- solo lee. Todas empiezan con el mismo bloque `params`, que fija el período
-- analizado; las fechas se interpretan en UTC.
--
-- Se excluye la clínica de demostración (sembrada por DemoDataSeeder), para que
-- el uso del equipo no se mezcle con el de las clínicas participantes.
--
-- Las pruebas de proporciones devuelven el estadístico z de dos proporciones
-- (sección 8.2.5): con α = 0,05 bilateral, |z| > 1,96 rechaza la hipótesis nula.
-- La prueba pareada de EXP03 devuelve el estadístico t de la diferencia media.
--
-- Cada bloque empieza con una línea «@metrica» y el identificador de la métrica:
-- las pruebas de integración de la API ejecutan cada uno contra datos conocidos
-- y verifican su resultado.
-- =============================================================================


-- @metrica DBM01
-- Tasa de activación de dueños por condición de EXP01 (medida principal).
-- Un dueño se activa si inicia sesión en los 30 días posteriores a la creación
-- de su acceso. Solo cuentan los accesos con 30 días ya cumplidos, para no
-- tomar como «no activado» a quien aún está dentro de su plazo.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
accesos AS (
  SELECT e.subject, e.occurred_at AS creado, a.condition
  FROM vetpass.usage_events e
  JOIN vetpass.experiment_assignments a ON a.subject = e.subject AND a.experiment_key = 'EXP01'
  CROSS JOIN params p
  WHERE e.name = 'owner_access_created'
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.occurred_at <= p.hasta - interval '30 days'
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
),
por_dueno AS (
  SELECT ac.condition,
         EXISTS (SELECT 1 FROM vetpass.usage_events s
                 WHERE s.subject = ac.subject AND s.name = 'owner_signed_in'
                   AND s.occurred_at >= ac.creado AND s.occurred_at < ac.creado + interval '30 days') AS activado
  FROM accesos ac
),
g AS (
  SELECT count(*) FILTER (WHERE condition = 'Control')::numeric AS n_c,
         count(*) FILTER (WHERE condition = 'Control' AND activado)::numeric AS x_c,
         count(*) FILTER (WHERE condition = 'Treatment')::numeric AS n_t,
         count(*) FILTER (WHERE condition = 'Treatment' AND activado)::numeric AS x_t
  FROM por_dueno
)
SELECT n_c AS duenos_control, x_c AS activados_control, round(x_c / nullif(n_c, 0), 4) AS tasa_control,
       n_t AS duenos_experimental, x_t AS activados_experimental, round(x_t / nullif(n_t, 0), 4) AS tasa_experimental,
       round(x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0), 4) AS diferencia,
       round((x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0))
             / nullif(sqrt(((x_c + x_t) / nullif(n_c + n_t, 0)) * (1 - (x_c + x_t) / nullif(n_c + n_t, 0))
                           * (1 / nullif(n_c, 0) + 1 / nullif(n_t, 0))), 0), 3) AS z
FROM g;


-- @metrica DBM02
-- Cartillas activas: mascotas con al menos una dosis aplicada en los últimos 12 meses.
WITH params AS (
  SELECT now() AS hasta, uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
)
SELECT count(DISTINCT vc.pet_id) AS cartillas_activas
FROM vetpass.doses d
JOIN vetpass.vaccination_cards vc ON vc.id = d.card_id
JOIN vetpass.pets pe ON pe.id = vc.pet_id
JOIN vetpass.clients cl ON cl.id = pe.client_id
CROSS JOIN params p
WHERE d.status = 'Applied'
  AND d.application_date >= (p.hasta - interval '12 months')::date
  AND cl.clinic_id <> p.clinica_demo;


-- @metrica DBM03
-- Clínicas activas: clínicas con al menos una dosis o una atención registrada en los últimos 30 días.
WITH params AS (
  SELECT now() AS hasta, uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
actividad AS (
  SELECT cl.clinic_id, d.application_date AS dia
  FROM vetpass.doses d
  JOIN vetpass.vaccination_cards vc ON vc.id = d.card_id
  JOIN vetpass.pets pe ON pe.id = vc.pet_id
  JOIN vetpass.clients cl ON cl.id = pe.client_id
  WHERE d.status = 'Applied'
  UNION ALL
  SELECT cl.clinic_id, v.visit_date
  FROM vetpass.visits v
  JOIN vetpass.pets pe ON pe.id = v.pet_id
  JOIN vetpass.clients cl ON cl.id = pe.client_id
)
SELECT count(DISTINCT a.clinic_id) AS clinicas_activas
FROM actividad a CROSS JOIN params p
WHERE a.dia >= (p.hasta - interval '30 days')::date
  AND a.clinic_id <> p.clinica_demo;


-- @metrica DBM04
-- Retención de clínicas a 90 días. La plataforma no guarda la fecha de alta de
-- una clínica: se toma como alta el registro de su primer cliente. Una clínica
-- se retiene si tiene actividad (dosis o atención) entre los días 60 y 90 desde su alta.
WITH params AS (
  SELECT now() AS hasta, uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
altas AS (
  SELECT cl.clinic_id, min(cl.created_at)::date AS alta
  FROM vetpass.clients cl CROSS JOIN params p
  WHERE cl.clinic_id <> p.clinica_demo
  GROUP BY cl.clinic_id
),
actividad AS (
  SELECT cl.clinic_id, d.application_date AS dia
  FROM vetpass.doses d
  JOIN vetpass.vaccination_cards vc ON vc.id = d.card_id
  JOIN vetpass.pets pe ON pe.id = vc.pet_id
  JOIN vetpass.clients cl ON cl.id = pe.client_id
  WHERE d.status = 'Applied'
  UNION ALL
  SELECT cl.clinic_id, v.visit_date
  FROM vetpass.visits v
  JOIN vetpass.pets pe ON pe.id = v.pet_id
  JOIN vetpass.clients cl ON cl.id = pe.client_id
),
elegibles AS (
  SELECT al.* FROM altas al CROSS JOIN params p WHERE al.alta <= (p.hasta - interval '90 days')::date
)
SELECT count(*) AS clinicas_con_90_dias,
       count(*) FILTER (WHERE EXISTS (
         SELECT 1 FROM actividad a
         WHERE a.clinic_id = el.clinic_id AND a.dia BETWEEN el.alta + 60 AND el.alta + 90)) AS retenidas,
       round(count(*) FILTER (WHERE EXISTS (
         SELECT 1 FROM actividad a
         WHERE a.clinic_id = el.clinic_id AND a.dia BETWEEN el.alta + 60 AND el.alta + 90))::numeric
             / nullif(count(*), 0), 4) AS retencion
FROM elegibles el;


-- @metrica DBM05
-- Tiempo de registro de una atención, EXP03 (medida principal). Diseño intra-sujeto:
-- el k-ésimo registro de control de cada persona se empareja con su k-ésimo
-- registro con plantillas. Devuelve las medianas, la diferencia media
-- (experimental − control, en segundos) y el estadístico t pareado.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
registros AS (
  SELECT e.subject, e.properties ->> 'variant' AS variante,
         (e.properties ->> 'durationSeconds')::int AS segundos,
         row_number() OVER (PARTITION BY e.subject, e.properties ->> 'variant' ORDER BY e.occurred_at) AS k
  FROM vetpass.usage_events e CROSS JOIN params p
  WHERE e.name = 'visit_saved'
    AND e.properties ? 'variant' AND e.properties ? 'durationSeconds'
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
),
pares AS (
  SELECT c.subject, c.segundos AS control, t.segundos AS experimental, t.segundos - c.segundos AS diferencia
  FROM registros c
  JOIN registros t ON t.subject = c.subject AND t.k = c.k AND t.variante = 'treatment'
  WHERE c.variante = 'control'
)
SELECT count(*) AS pares,
       count(DISTINCT subject) AS participantes,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY control) AS mediana_control,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY experimental) AS mediana_experimental,
       round(avg(diferencia), 2) AS diferencia_media,
       round(stddev_samp(diferencia), 2) AS desviacion_diferencias,
       round(avg(diferencia) / nullif(stddev_samp(diferencia) / sqrt(count(*)::numeric), 0), 3) AS t
FROM pares;


-- @metrica DBM06
-- Comprensión de la próxima dosis por condición de EXP02 (medida principal).
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
respuestas AS (
  SELECT e.properties ->> 'variant' AS variante, (e.properties ->> 'correct')::boolean AS correcta
  FROM vetpass.usage_events e CROSS JOIN params p
  WHERE e.name = 'next_dose_answered'
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
),
g AS (
  SELECT count(*) FILTER (WHERE variante = 'control')::numeric AS n_c,
         count(*) FILTER (WHERE variante = 'control' AND correcta)::numeric AS x_c,
         count(*) FILTER (WHERE variante = 'treatment')::numeric AS n_t,
         count(*) FILTER (WHERE variante = 'treatment' AND correcta)::numeric AS x_t
  FROM respuestas
)
SELECT n_c AS respuestas_control, x_c AS correctas_control, round(x_c / nullif(n_c, 0), 4) AS tasa_control,
       n_t AS respuestas_experimental, x_t AS correctas_experimental, round(x_t / nullif(n_t, 0), 4) AS tasa_experimental,
       round(x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0), 4) AS diferencia,
       round((x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0))
             / nullif(sqrt(((x_c + x_t) / nullif(n_c + n_t, 0)) * (1 - (x_c + x_t) / nullif(n_c + n_t, 0))
                           * (1 / nullif(n_c, 0) + 1 / nullif(n_t, 0))), 0), 3) AS z
FROM g;


-- @metrica DBM07
-- Tasa de clic en «Solicitar una demostración» por condición de EXP05 (medida
-- principal). Cuenta visitantes, no visitas: cada visitante tiene una condición.
-- EXP05 es una prueba direccional (sección 8.2.5): z orienta, no decide.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta
),
visitantes AS (
  SELECT e.subject, min(e.properties ->> 'variant') AS variante,
         bool_or(e.name = 'landing_cta_clicked') AS hizo_clic
  FROM vetpass.usage_events e CROSS JOIN params p
  WHERE e.name IN ('landing_viewed', 'landing_cta_clicked')
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
  GROUP BY e.subject
),
g AS (
  SELECT count(*) FILTER (WHERE variante = 'control')::numeric AS n_c,
         count(*) FILTER (WHERE variante = 'control' AND hizo_clic)::numeric AS x_c,
         count(*) FILTER (WHERE variante = 'treatment')::numeric AS n_t,
         count(*) FILTER (WHERE variante = 'treatment' AND hizo_clic)::numeric AS x_t
  FROM visitantes
)
SELECT n_c AS visitantes_control, x_c AS clics_control, round(x_c / nullif(n_c, 0), 4) AS tasa_control,
       n_t AS visitantes_experimental, x_t AS clics_experimental, round(x_t / nullif(n_t, 0), 4) AS tasa_experimental,
       round(x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0), 4) AS diferencia,
       round((x_t / nullif(n_t, 0) - x_c / nullif(n_c, 0))
             / nullif(sqrt(((x_c + x_t) / nullif(n_c + n_t, 0)) * (1 - (x_c + x_t) / nullif(n_c + n_t, 0))
                           * (1 / nullif(n_c, 0) + 1 / nullif(n_t, 0))), 0), 3) AS z
FROM g;


-- @metrica DBM08
-- Retorno del dueño: dueños activados que abren la aplicación al menos dos
-- veces en los 30 días posteriores a su primera sesión. Se desglosa por
-- condición de EXP01, de la que es medida secundaria. Solo cuentan los dueños
-- con 30 días cumplidos desde su activación.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
activaciones AS (
  SELECT e.subject, min(e.occurred_at) AS activado
  FROM vetpass.usage_events e CROSS JOIN params p
  WHERE e.name = 'owner_signed_in'
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
  GROUP BY e.subject
  HAVING min(e.occurred_at) <= (SELECT hasta FROM params) - interval '30 days'
),
por_dueno AS (
  SELECT coalesce(a.condition, 'Sin EXP01') AS condicion,
         (SELECT count(*) FROM vetpass.usage_events o
          WHERE o.subject = ac.subject AND o.name = 'app_opened'
            AND o.occurred_at >= ac.activado AND o.occurred_at < ac.activado + interval '30 days') >= 2 AS retorna
  FROM activaciones ac
  LEFT JOIN vetpass.experiment_assignments a ON a.subject = ac.subject AND a.experiment_key = 'EXP01'
)
SELECT condicion, count(*) AS activados, count(*) FILTER (WHERE retorna) AS retornan,
       round(count(*) FILTER (WHERE retorna)::numeric / nullif(count(*), 0), 4) AS tasa_retorno
FROM por_dueno
GROUP BY condicion
ORDER BY condicion;


-- @metrica DBM09_DBM11
-- Consultas de la cartilla (DBM09) y del historial (DBM11) por apertura de la
-- aplicación, por condición de EXP02: medida secundaria y de control.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
eventos AS (
  SELECT coalesce(a.condition, 'Sin EXP02') AS condicion, e.name
  FROM vetpass.usage_events e
  CROSS JOIN params p
  LEFT JOIN vetpass.experiment_assignments a ON a.subject = e.subject AND a.experiment_key = 'EXP02'
  WHERE e.name IN ('app_opened', 'card_viewed', 'history_viewed')
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
)
SELECT condicion,
       count(*) FILTER (WHERE name = 'app_opened') AS aperturas,
       count(*) FILTER (WHERE name = 'card_viewed') AS cartillas,
       count(*) FILTER (WHERE name = 'history_viewed') AS historiales,
       round(count(*) FILTER (WHERE name = 'card_viewed')::numeric
             / nullif(count(*) FILTER (WHERE name = 'app_opened'), 0), 3) AS dbm09_cartillas_por_apertura,
       round(count(*) FILTER (WHERE name = 'history_viewed')::numeric
             / nullif(count(*) FILTER (WHERE name = 'app_opened'), 0), 3) AS dbm11_historiales_por_apertura
FROM eventos
GROUP BY condicion
ORDER BY condicion;


-- @metrica DBM10
-- Tiempo para dar acceso, por condición de EXP01 (medida de control). El
-- diálogo lo abre el personal y el acceso pertenece al dueño, de modo que los
-- dos eventos no comparten seudónimo: cada acceso se empareja con la apertura
-- del diálogo más reciente de la misma clínica en los 30 minutos anteriores.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
accesos AS (
  SELECT e.clinic_id, e.occurred_at AS creado, a.condition
  FROM vetpass.usage_events e
  JOIN vetpass.experiment_assignments a ON a.subject = e.subject AND a.experiment_key = 'EXP01'
  CROSS JOIN params p
  WHERE e.name = 'owner_access_created'
    AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
    AND e.clinic_id IS DISTINCT FROM p.clinica_demo
),
emparejados AS (
  SELECT ac.condition,
         extract(epoch FROM ac.creado - (
           SELECT max(d.occurred_at) FROM vetpass.usage_events d
           WHERE d.name = 'access_dialog_opened' AND d.clinic_id = ac.clinic_id
             AND d.occurred_at <= ac.creado AND d.occurred_at > ac.creado - interval '30 minutes')) AS segundos
  FROM accesos ac
)
SELECT condition AS condicion, count(segundos) AS accesos_emparejados,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY segundos) AS mediana_segundos
FROM emparejados
WHERE segundos IS NOT NULL
GROUP BY condition
ORDER BY condition;


-- @metrica DBM12
-- Atenciones incompletas: diagnóstico de menos de 10 caracteres (medida de control de EXP03).
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
)
SELECT count(*) AS atenciones,
       count(*) FILTER (WHERE length(trim(v.diagnosis)) < 10) AS incompletas,
       round(count(*) FILTER (WHERE length(trim(v.diagnosis)) < 10)::numeric / nullif(count(*), 0), 4) AS tasa
FROM vetpass.visits v
JOIN vetpass.pets pe ON pe.id = v.pet_id
JOIN vetpass.clients cl ON cl.id = pe.client_id
CROSS JOIN params p
WHERE v.created_at >= p.desde AND v.created_at < p.hasta
  AND cl.clinic_id <> p.clinica_demo;


-- @metrica EXP04
-- Uso de la aplicación (exploratorio): aperturas por día de la semana y franja
-- horaria en Lima, de dueños con la cuenta activada hace al menos 30 días.
WITH params AS (
  SELECT timestamptz '2026-12-03' AS desde, now() AS hasta,
         uuid '33333333-3333-4333-8333-000000000001' AS clinica_demo
),
veteranos AS (
  SELECT e.subject
  FROM vetpass.usage_events e
  WHERE e.name = 'owner_signed_in'
  GROUP BY e.subject
  HAVING min(e.occurred_at) <= (SELECT hasta FROM params) - interval '30 days'
)
SELECT extract(isodow FROM e.occurred_at AT TIME ZONE 'America/Lima')::int AS dia_semana,
       CASE
         WHEN extract(hour FROM e.occurred_at AT TIME ZONE 'America/Lima') < 12 THEN 'mañana'
         WHEN extract(hour FROM e.occurred_at AT TIME ZONE 'America/Lima') < 19 THEN 'tarde'
         ELSE 'noche'
       END AS franja,
       count(*) AS aperturas,
       count(DISTINCT e.subject) AS duenos
FROM vetpass.usage_events e
JOIN veteranos v ON v.subject = e.subject
CROSS JOIN params p
WHERE e.name = 'app_opened'
  AND e.occurred_at >= p.desde AND e.occurred_at < p.hasta
  AND e.clinic_id IS DISTINCT FROM p.clinica_demo
GROUP BY 1, 2
ORDER BY 1, 2;


-- @metrica BALANCE
-- Control de calidad: reparto de las asignaciones por experimento. Un
-- desequilibrio fuerte (chi² > 3,84 con un grado de libertad) indica un
-- problema en la asignación, y los resultados del experimento no son fiables.
SELECT experiment_key AS experimento,
       count(*) FILTER (WHERE condition = 'Control') AS control,
       count(*) FILTER (WHERE condition = 'Treatment') AS experimental,
       round((count(*) FILTER (WHERE condition = 'Control') - count(*) FILTER (WHERE condition = 'Treatment'))^2::numeric
             / nullif(count(*), 0), 3) AS chi2
FROM vetpass.experiment_assignments
GROUP BY experiment_key
ORDER BY experiment_key;
