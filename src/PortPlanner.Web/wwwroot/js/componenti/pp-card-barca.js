"use strict";
// La card di un sito nella Vista Live: con la barca presente oppure libero.
// "evidenziata" ed "etichetta" servono alla Home del capogruppo ("Il tuo team").
Vue.component("pp-card-barca", {
    props: {
        sito: { type: String, required: true },
        barca: { type: String, default: null },
        url: { type: String, required: true },
        evidenziata: { type: Boolean, default: false },
        etichetta: { type: String, default: null }
    },
    template: `
        <a :href="url" class="pp-card-barca card h-100 text-center text-decoration-none position-relative"
           :class="[barca ? 'border-primary' : 'pp-card-libera', { 'pp-card-evidenziata': evidenziata }]">
            <span v-if="etichetta" class="badge rounded-pill text-bg-primary position-absolute top-0 end-0 m-2">{{ etichetta }}</span>
            <span class="card-body">
                <i class="fa-solid fa-2x mb-2" :class="barca ? 'fa-ship text-body' : 'fa-water text-secondary'" aria-hidden="true"></i>
                <span class="d-block fw-bold text-body">{{ sito }}</span>
                <span class="d-block small text-secondary">{{ barca || 'Libero' }}</span>
            </span>
        </a>`
});
//# sourceMappingURL=pp-card-barca.js.map