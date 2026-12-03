<script setup>
/**
 * Invitación impresa para el dueño (US19, condición experimental de EXP01).
 *
 * La clínica la entrega al dar acceso: el código QR lleva a la descarga de la
 * aplicación y la tarjeta recuerda con qué usuario ingresar. La contraseña
 * temporal no se imprime (US19-E2): una tarjeta olvidada en el mostrador no
 * debe abrir la cuenta de nadie.
 *
 * La tarjeta no se ve en pantalla. Se monta junto al body para que, al
 * imprimir, sea lo único que sale en el papel.
 */
import { onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import QRCode from 'qrcode';

const props = defineProps({
  email: { type: String, required: true },
  ownerName: { type: String, required: true },
  clinicName: { type: String, default: '' }
});

/** Última versión publicada del APK (sección 7.3 del informe). */
const DOWNLOAD_URL = import.meta.env.VITE_APP_DOWNLOAD_URL
  ?? 'https://github.com/1ASI0732-2620-9086-DEIS-TF/vetpass/releases/latest/download/vetpass.apk';

const { t } = useI18n();
const qr = ref('');
let qrReady = Promise.resolve();

onMounted(() => {
  qrReady = QRCode.toDataURL(DOWNLOAD_URL, { margin: 1, width: 360, errorCorrectionLevel: 'M' })
    .then((image) => { qr.value = image; });
});

/** Imprime solo la tarjeta, una vez que el código QR está listo. */
async function print() {
  await qrReady;
  document.body.classList.add('vp-printing');
  window.addEventListener('afterprint', () => document.body.classList.remove('vp-printing'), { once: true });
  window.print();
}

defineExpose({ print });
</script>

<template>
  <Teleport to="body">
    <section class="vp-print-only vp-invitation" :aria-label="t('invitation.title', { name: props.ownerName })">
      <p class="brand">VetPass</p>
      <h1>{{ t('invitation.title', { name: props.ownerName }) }}</h1>
      <p class="lead">{{ t('invitation.lead', { clinic: props.clinicName }) }}</p>

      <div class="body">
        <img v-if="qr" :src="qr" :alt="t('invitation.qrAlt')" class="qr">
        <ol>
          <li>{{ t('invitation.download') }}</li>
          <li>
            {{ t('invitation.user') }}
            <strong class="email">{{ props.email }}</strong>
          </li>
          <li>{{ t('invitation.password') }}</li>
        </ol>
      </div>

      <p class="footer">{{ t('invitation.footer') }}</p>
    </section>
  </Teleport>
</template>

<style scoped>
.vp-invitation {
  max-width: 15cm; margin: 1cm auto; padding: 1cm;
  border: 1px solid #cbd5e1; border-radius: 12px;
  font-family: var(--vp-font-ui); color: #0f172a;
}
.brand { font-family: var(--vp-font-brand); font-weight: 600; color: #0f766e; font-size: 14pt; }
h1 { font-family: var(--vp-font-brand); font-size: 18pt; margin: 4pt 0; }
.lead { font-size: 11pt; color: #475569; }
.body { display: flex; gap: 1cm; align-items: center; margin: .8cm 0; }
.qr { width: 4.5cm; height: 4.5cm; flex: none; }
ol { padding-left: 1.2em; font-size: 11pt; line-height: 1.6; }
.email { display: block; font-family: ui-monospace, monospace; }
.footer { font-size: 9pt; color: #475569; }
</style>
