"use strict";
// La griglia sito per giorno: intestazione dei giorni, una riga per sito, barre delle barche e celle.
// Il contenuto delle celle lo decide la pagina con lo slot "cella".
Vue.component("pp-griglia", {
    props: {
        colonne: { type: Array, required: true },
        righe: { type: Array, required: true }
    },
    template: `
        <div class="pp-griglia" :style="{ '--pp-colonne': colonne.length }">
            <div class="pp-griglia-riga pp-griglia-testata">
                <div class="pp-griglia-sito"></div>
                <div v-for="c in colonne" :key="c.etichetta" class="pp-griglia-giorno small fw-bold"
                     :class="{ 'text-bg-primary rounded-top': c.oggi }">
                    {{ c.etichetta }}
                    <span v-if="c.oggi" class="d-block fw-normal">Oggi</span>
                </div>
            </div>
            <div v-for="riga in righe" :key="riga.nome" class="pp-griglia-riga">
                <div class="pp-griglia-sito small fw-bold">{{ riga.nome }}</div>
                <component :is="cella.url ? 'a' : 'div'" v-for="(cella, i) in riga.celle" :key="'cella' + i"
                           :href="cella.url" :title="cella.url ? cella.descrizione : null" :aria-label="cella.url ? cella.descrizione : null"
                           class="pp-griglia-cella" :class="{ 'bg-primary-subtle': cella.evidenziata }"
                           :style="{ gridColumn: i + 2 }">
                    <slot name="cella" :cella="cella"></slot>
                </component>
                <a v-for="barra in riga.barre" :key="barra.url" :href="barra.url"
                   class="pp-griglia-barra badge text-bg-primary text-start text-truncate text-decoration-none"
                   :style="{ gridColumn: (barra.inizio + 2) + ' / span ' + barra.durata }">
                    <i class="fa-solid fa-ship" aria-hidden="true"></i>&nbsp;{{ barra.etichetta }}
                </a>
            </div>
        </div>`
});
//# sourceMappingURL=pp-griglia.js.map