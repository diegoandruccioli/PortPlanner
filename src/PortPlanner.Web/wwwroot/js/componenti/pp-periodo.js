"use strict";
// Il controllo "7 giorni / 31 giorni" delle griglie. Si usa con :value e l'evento "input".
Vue.component("pp-periodo", {
    props: {
        value: { type: Number, required: true }
    },
    template: `
        <div class="btn-group btn-group-sm" role="group" aria-label="Periodo">
            <template v-for="n in [7, 31]">
                <input type="radio" class="btn-check" :id="'periodo' + _uid + '-' + n" :name="'periodo' + _uid" :key="'scelta' + n"
                       :checked="value === n" autocomplete="off" @change="$emit('input', n)">
                <label class="btn btn-outline-primary px-3" :for="'periodo' + _uid + '-' + n" :key="'nome' + n">{{ n }} giorni</label>
            </template>
        </div>`
});
//# sourceMappingURL=pp-periodo.js.map