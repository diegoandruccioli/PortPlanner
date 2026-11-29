//#hash:6T5BVk4b1cg=
declare module Supervisore.Home.Server {
	/** La Live home del supervisore: Vista Live di oggi e griglia dei prossimi giorni. */
	interface indexViewModel {
		urlDati: string;
		sitiAdesso: Supervisore.Home.Server.sitoAdessoViewModel[];
		colonne: PortPlanner.Griglia.Server.colonnaGrigliaViewModel[];
		righe: PortPlanner.Griglia.Server.rigaGrigliaViewModel[];
	}
	interface sitoAdessoViewModel {
		sito: string;
		/** Vuoto se oggi il sito è libero. */
		barca: string;
		url: string;
	}
}
