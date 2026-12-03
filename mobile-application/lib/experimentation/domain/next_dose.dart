/// Días desde [today] hasta la fecha [iso] (aaaa-mm-dd): negativos si ya pasó.
/// Se cuentan días de calendario, no períodos de 24 horas, porque así habla
/// el dueño de «mañana» o «en tres días».
int daysUntil(String iso, DateTime today) {
  final date = DateTime.utc(
      int.parse(iso.substring(0, 4)), int.parse(iso.substring(5, 7)), int.parse(iso.substring(8, 10)));
  final day = DateTime.utc(today.year, today.month, today.day);
  return date.difference(day).inDays;
}

/// Las tres respuestas de la pregunta de EXP02 (US21-E1). Son plazos y no
/// fechas, para medir si el dueño sabe cuándo volver sin pedirle que recuerde
/// un día exacto (DBM06).
enum DoseWindow { thisWeek, thisMonth, later }

/// Plazo en que cae la próxima dosis. Una dosis vencida cuenta como «esta
/// semana»: lo que el dueño debe saber es que ya le toca volver.
DoseWindow windowOf(int days) => days <= 7
    ? DoseWindow.thisWeek
    : days <= 30
        ? DoseWindow.thisMonth
        : DoseWindow.later;
