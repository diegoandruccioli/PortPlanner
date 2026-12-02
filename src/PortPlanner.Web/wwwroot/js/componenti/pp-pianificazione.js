"use strict";
// La griglia della Pianificazione: giorni sulle colonne; ogni sito ha la riga delle barche e una riga per slot.
Vue.component("pp-pianificazione", {
    mixins: [ppAltezzaGriglia],
    props: {
        colonne: { type: Array, required: true },
        siti: { type: Array, required: true },
        periodo: { type: String, default: null },
        // Su finestre basse restano comunque l'intestazione e circa due siti.
        altezzaMinima: { type: Number, default: 440 }
    },
    template: `
        <div>
        <div ref="area" class="pp-piano" :style="{ '--pp-colonne': colonne.length }">
            <div class="pp-piano-blocco pp-piano-testata">
                <div class="pp-piano-angolo"></div>
                <div v-for="(c, i) in colonne" :key="'giorno' + i" class="pp-piano-giorno small fw-bold"
                     :class="{ 'text-bg-primary rounded-top': c.oggi }">
                    {{ c.numero }}
                    <span class="d-block fw-normal pp-piano-minuto">{{ c.sigla }}</span>
                </div>
            </div>
            <div v-for="sito in siti" :key="sito.nome" class="pp-piano-blocco">
                <div class="pp-piano-sito small fw-bold">{{ sito.nome }}</div>
                <div class="pp-piano-orario pp-piano-riga-barche"></div>
                <a v-for="barra in sito.barre" :key="barra.url" :href="barra.url" :title="barra.etichetta" :aria-label="barra.etichetta"
                   class="pp-piano-barra badge text-bg-primary text-start text-truncate text-decoration-none"
                   :style="{ gridColumn: (barra.inizio + 3) + ' / span ' + barra.durata }">
                    <i class="fa-solid fa-ship" aria-hidden="true"></i>&nbsp;{{ barra.etichetta }}
                </a>
                <template v-for="(riga, r) in sito.righe">
                    <div class="pp-piano-orario text-secondary pp-piano-minuto" :key="'orario' + r" :style="{ gridRow: r + 2 }">{{ riga.orario }}</div>
                    <component :is="cella.url ? 'a' : 'div'" v-for="(cella, i) in riga.celle" :key="r + '-' + i"
                               :href="cella.url" :title="cella.url ? cella.descrizione : null" :aria-label="cella.url ? cella.descrizione : null"
                               class="pp-piano-cella small"
                               :class="{ 'bg-primary-subtle text-primary-emphasis': cella.team, 'pp-slot-bloccato': !cella.team && cella.nonLavorativo }"
                               :style="{ gridRow: r + 2, gridColumn: i + 3 }">
                        <span v-if="cella.team" class="fw-bold text-truncate mw-100">{{ cella.team }}</span>
                        <span v-if="cella.daSupervisore || cella.anomalie.length" class="d-flex gap-1 pp-piano-minuto">
                            <i v-if="cella.daSupervisore" class="fa-solid fa-shield-halved" aria-hidden="true"></i>
                            <i v-if="cella.anomalie.length" class="fa-solid fa-triangle-exclamation text-warning-emphasis" aria-hidden="true"></i>
                        </span>
                    </component>
                </template>
            </div>
        </div>
        <p v-if="periodo && daScorrere" class="pp-griglia-scorri small text-secondary text-end mt-1 mb-0">
            scorri <i class="fa-solid fa-arrow-right" aria-hidden="true"></i> &middot; {{ periodo }}
        </p>
        </div>`
});
//# sourceMappingURL=pp-pianificazione.js.map