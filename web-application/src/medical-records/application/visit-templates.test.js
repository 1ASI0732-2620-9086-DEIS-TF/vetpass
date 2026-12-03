import { beforeEach, describe, expect, it } from 'vitest';
import { countVisitSaved, secondsBetween, visitsSaved, VISIT_TEMPLATES } from './visit-templates';
import es from '../../shared/i18n/es';
import en from '../../shared/i18n/en';

beforeEach(() => localStorage.clear());

describe('plantillas de motivos frecuentes', () => {
  it('son las cinco de la Experiment Card, con sus textos en ambos idiomas', () => {
    expect(VISIT_TEMPLATES).toHaveLength(5);
    for (const messages of [es, en]) {
      for (const key of VISIT_TEMPLATES) {
        expect(Object.keys(messages.visit.templates[key])).toEqual(['label', 'reason', 'diagnosis', 'treatment']);
      }
    }
  });

  it('cuenta las atenciones guardadas por usuario', () => {
    countVisitSaved('u1');
    countVisitSaved('u1');
    countVisitSaved('u2');

    expect(visitsSaved('u1')).toBe(2);
    expect(visitsSaved('u2')).toBe(1);
    expect(visitsSaved('u3')).toBe(0);
  });

  it('mide la duración en segundos enteros y dentro del rango admitido', () => {
    expect(secondsBetween(1_000, 48_400)).toBe(47);
    expect(secondsBetween(5_000, 1_000)).toBe(0);
    expect(secondsBetween(0, 100_000_000)).toBe(86_400);
  });
});
