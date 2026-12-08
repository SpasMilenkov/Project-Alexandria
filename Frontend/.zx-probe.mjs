import { ZxcvbnFactory } from "@zxcvbn-ts/core";
import * as common from "@zxcvbn-ts/language-common";
import * as english from "@zxcvbn-ts/language-en";

const zxcvbn = new ZxcvbnFactory({
  dictionary: { ...common.dictionary, ...english.dictionary },
  graphs: common.adjacencyGraphs,
  translations: english.translations,
  useLevenshteinDistance: true,
});

for (const password of process.argv.slice(2)) {
  const result = zxcvbn.check(password, ["alexandria"]);
  console.log(password, "score", result.score, "log10", result.guessesLog10.toFixed(2));
  console.log("  offline slow:", result.crackTimes.offlineSlowHashingXPerSecond.display);
  for (const m of result.sequence) {
    console.log(
      "  ",
      m.pattern,
      JSON.stringify(m.token),
      m.dictionaryName ?? "",
      "rank",
      m.rank ?? "",
      "log10",
      Math.log10(m.guesses).toFixed(2),
    );
  }
}
