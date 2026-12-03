/**
 * Plantillas de motivos frecuentes (US22, condición experimental de EXP03):
 * los cinco motivos de la Experiment Card. Cada una completa el motivo y una
 * estructura sugerida del diagnóstico y del tratamiento; los textos viven en
 * i18n, bajo `visit.templates`.
 */
export const VISIT_TEMPLATES = ['annualCheckup', 'vaccination', 'deworming', 'weightCheck', 'dermatology'];

const storageKey = (userId) => `vetpass.exp03.atenciones.${userId}`;

/**
 * Atenciones que el usuario guardó desde que participa en EXP03, en este
 * navegador. Fija qué condición le toca a la siguiente, porque las
 * condiciones se alternan (sección 8.2.4).
 */
export function visitsSaved(userId) {
  try {
    return Number(localStorage.getItem(storageKey(userId))) || 0;
  } catch {
    return 0;
  }
}

export function countVisitSaved(userId) {
  try {
    localStorage.setItem(storageKey(userId), String(visitsSaved(userId) + 1));
  } catch { /* sin almacenamiento: la siguiente repite la condición */ }
}

/** Segundos enteros entre dos marcas de tiempo, dentro del rango que admite la API (DBM05). */
export function secondsBetween(start, end) {
  return Math.min(Math.max(Math.round((end - start) / 1000), 0), 86_400);
}
