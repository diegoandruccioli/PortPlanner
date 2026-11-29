//#hash:+JT+pmMipCU=
declare module Supervisore.Home.Server {
	/** La Live home del supervisore: Vista Live di oggi e griglia dei prossimi giorni. */
	interface indexViewModel {
		urlDati: string;
		sitiAdesso: Supervisore.Home.Server.sitoAdessoViewModel[];
		settimana: PortPlanner.Griglia.Server.periodoGrigliaViewModel;
		mese: PortPlanner.Griglia.Server.periodoGrigliaViewModel;
	}
	interface sitoAdessoViewModel {
		sito: string;
		/** Vuoto se oggi il sito è libero. */
		barca: string;
		url: string;
	}
}
