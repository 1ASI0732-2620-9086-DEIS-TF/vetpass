/* ==========================================================================
   VetPass — Landing Page · EXP05 (US23)
   Prueba A/B del título principal (sección 8.2.4): la visita se sortea en el
   navegador entre el título actual y uno dirigido a la clínica, y se miden
   las visitas y los clics en «Solicitar una demostración» de cada condición
   (DBM07). El sorteo ocurre aquí, sin esperar a la API, para que el título no
   cambie después de mostrarse.

   No se recoge ningún dato del visitante: solo un identificador aleatorio y
   la condición, guardados en su navegador.
   Este archivo se carga antes que i18n.js, que traduce el título ya elegido.
   ========================================================================== */
(() => {
  'use strict';

  const EN_DESARROLLO = location.protocol === 'file:' ||
    ['localhost', '127.0.0.1'].includes(location.hostname);
  const API_URL = EN_DESARROLLO ? 'http://localhost:5199/api/v1' : 'https://vetpass-api.vercel.app/api/v1';

  const leer = (clave) => {
    try { return localStorage.getItem(clave); } catch { return null; }
  };
  const guardar = (clave, valor) => {
    try { localStorage.setItem(clave, valor); } catch { /* navegación privada */ }
  };

  /** Valor guardado, o el que se genera y se guarda la primera vez. */
  const recordado = (clave, generar, valido) => {
    const guardado = leer(clave);
    if (guardado && valido(guardado)) return guardado;
    const nuevo = generar();
    guardar(clave, nuevo);
    return nuevo;
  };

  const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  const visitante = recordado('vetpass.visitante', () => crypto.randomUUID(), (v) => UUID.test(v));

  // La misma visita ve siempre el mismo título (TS06-E1).
  const variante = recordado('vetpass.exp05',
    () => (Math.random() < 0.5 ? 'control' : 'treatment'),
    (v) => v === 'control' || v === 'treatment');

  /** Envía un evento sin bloquear la página; si falla, la visita sigue igual. */
  const registrar = (nombre) => {
    fetch(`${API_URL}/events`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: nombre, visitorId: visitante, properties: { variant: variante } }),
      keepalive: true
    }).catch(() => { /* la medición es prescindible */ });
  };

  if (variante === 'treatment') {
    const titulo = document.querySelector('[data-i18n="hero.titulo"]');
    if (titulo) {
      titulo.dataset.i18n = 'hero.tituloClinicas';
      titulo.textContent = 'Los antecedentes de cada paciente, en segundos y sin buscar en cuadernos';
    }
  }
  document.documentElement.dataset.exp05 = variante;

  registrar('landing_viewed');
  document.querySelector('[data-cta-principal]')
    ?.addEventListener('click', () => registrar('landing_cta_clicked'));
})();
