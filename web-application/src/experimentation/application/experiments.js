import { experimentationApi } from '../infrastructure/experimentation.api';

/** Experimentos del capítulo VIII que usa la aplicación web. */
export const EXPERIMENTS = {
  activationInvitation: 'EXP01',
  visitTemplates: 'EXP03'
};

export const CONTROL = 'control';
export const TREATMENT = 'treatment';

/**
 * Registra un evento sin que la interfaz lo espere ni falle por él: medir
 * nunca puede impedir que el personal atienda. Las propiedades vacías no se
 * envían.
 */
export function track(name, properties = {}) {
  const sent = Object.fromEntries(
    Object.entries(properties).filter(([, value]) => value !== null && value !== undefined));
  experimentationApi.record(name, sent).catch(() => { /* la medición es prescindible */ });
}

/**
 * Condición del experimento, o null si no participa. Ante cualquier falla
 * también es null: la aplicación muestra la versión actual, que es la de
 * control, y el evento sale sin variante para no contaminar la comparación.
 */
export async function conditionOf(experiment, clientId = null) {
  try {
    const { data } = await experimentationApi.assign(experiment, clientId);
    return data.participating ? data.condition : null;
  } catch {
    return null;
  }
}

/**
 * EXP03 es intra-sujeto: cada participante registra atenciones con y sin
 * plantillas, en orden alternado (sección 8.2.4). La asignación de la API fija
 * con qué condición empieza; desde ahí, cada atención guardada cambia de
 * condición.
 */
export function alternatingCondition(first, visitsSaved) {
  if (first !== CONTROL && first !== TREATMENT) return null;
  if (visitsSaved % 2 === 0) return first;
  return first === CONTROL ? TREATMENT : CONTROL;
}
