import { http } from '../../shared/infrastructure/http';

export const experimentationApi = {
  /** Un evento del plan de seguimiento (TS05, sección 8.2.8). */
  record: (name, properties) => http.post('/events', { name, properties }),

  /** Condición de un experimento para el usuario o, si es sobre dueños, para un cliente (TS06). */
  assign: (experiment, clientId = null) => http.post(`/experiments/${experiment}/assignment`, { clientId })
};
