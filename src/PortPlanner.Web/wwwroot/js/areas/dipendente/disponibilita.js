const interruttoriDisponibilita = document.querySelectorAll("[data-disponibilita-interruttore]");
const conteggioDisponibilita = document.querySelector("[data-conteggio-disponibilita]");

if (conteggioDisponibilita) {
    const aggiornaConteggio = () => {
        const disponibili = Array.from(interruttoriDisponibilita).filter(interruttore => interruttore.checked).length;
        const giorno = disponibili === 1 ? "giorno" : "giorni";
        conteggioDisponibilita.textContent = `${disponibili} ${giorno} disponibili`;
    };

    interruttoriDisponibilita.forEach(interruttore => interruttore.addEventListener("change", aggiornaConteggio));
}
