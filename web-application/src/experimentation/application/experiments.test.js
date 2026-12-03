import { beforeEach, describe, expect, it, vi } from 'vitest';
import { alternatingCondition, conditionOf, track } from './experiments';
import { experimentationApi } from '../infrastructure/experimentation.api';

vi.mock('../infrastructure/experimentation.api', () => ({
  experimentationApi: { record: vi.fn(), assign: vi.fn() }
}));

beforeEach(() => vi.resetAllMocks());

describe('alternatingCondition', () => {
  it('empieza con la condición asignada y alterna en cada atención guardada', () => {
    expect([0, 1, 2, 3].map((n) => alternatingCondition('treatment', n)))
      .toEqual(['treatment', 'control', 'treatment', 'control']);
    expect([0, 1].map((n) => alternatingCondition('control', n))).toEqual(['control', 'treatment']);
  });

  it('sin asignación no hay condición', () => {
    expect(alternatingCondition(null, 0)).toBeNull();
  });
});

describe('conditionOf', () => {
  it('devuelve la condición de quien participa', async () => {
    experimentationApi.assign.mockResolvedValue({ data: { participating: true, condition: 'treatment' } });

    expect(await conditionOf('EXP01', 'c1')).toBe('treatment');
    expect(experimentationApi.assign).toHaveBeenCalledWith('EXP01', 'c1');
  });

  it('devuelve null si no participa o si la API falla', async () => {
    experimentationApi.assign.mockResolvedValueOnce({ data: { participating: false, condition: null } });
    experimentationApi.assign.mockRejectedValueOnce(new Error('Network Error'));

    expect(await conditionOf('EXP02')).toBeNull();
    expect(await conditionOf('EXP02')).toBeNull();
  });
});

describe('track', () => {
  it('envía solo las propiedades con valor y no falla si la API no responde', async () => {
    experimentationApi.record.mockRejectedValue(new Error('Network Error'));

    expect(() => track('visit_saved', { durationSeconds: 42, variant: null, hasPrescription: false })).not.toThrow();
    expect(experimentationApi.record).toHaveBeenCalledWith('visit_saved', { durationSeconds: 42, hasPrescription: false });
  });
});
