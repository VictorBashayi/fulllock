package com.f1controller.engineer

/** Question numbers, shared with the PC. */
enum class Topic(val code: Int) {
    GAP(1), CATCHING(2), POSITION(3), LAPS_LEFT(4), TYRES(5), TYRE_TEMPS(6), TYRE_AGE(7), LAST_LAP(8),
    BEST_LAP(9), SECTOR_LOSS(10), FUEL(11), BATTERY(12), FLAGS(13), RAIN(14), DAMAGE(15), SUMMARY(16),
    PIT_WINDOW(17), PIT_REJOIN(18), CAR_TYRES(19), PENALTIES(20)
}

enum class Target(val code: Int) { NONE(0), AHEAD(1), BEHIND(2), FRONT_LEFT(3), FRONT_RIGHT(4), REAR_LEFT(5), REAR_RIGHT(6) }

sealed interface Heard {
    data class Ask(val topic: Topic, val target: Target) : Heard
    object SayAgain : Heard
    object Copy : Heard
    object Quiet : Heard
    object Talk : Heard
    object NotYet : Heard
    object Unknown : Heard
}

/** Every word the recogniser may return: the parser's own plus everyday filler. */
val RACE_WORDS: List<String> = """
    gap interval ahead behind front guy car him he his he's their they me i i'm i'll am
    catch catching caught closing gaining pulling away getting being far close
    position place places p where lap laps left remaining many go long final last previous time times
    tyre tyres tire tires rubber grip wear worn temperature temperatures temps temp hot cold overheating old age
    best sector sectors losing lose lost fuel save saving lift coast battery charge deployment
    safety virtual flag flags yellow red blue rain raining rainy weather wet forecast damp
    damage damaged broken wing floor diffuser
    how doing looking going status update report
    say again repeat what did copy roger understood got thanks ok okay
    quiet silence shut up leave alone stop talking talk speak don't no not why
    pit pits pitting pitted box boxing undercut teammate leader leading lead penalty penalties warnings
    warning limits delta fastest engine gearbox brake brakes stopped traffic latest heavy pace strategy next
    intermediates wets stay out come in who who's when make end finish part half every gaps much life longer
    survive number need will can which should risk good more keep did very
    a an the is are was were be it it's of on to at for and or my your you we us our do does has have had if this
    that these those them under with about from now then just so very too there here some any can't
    what's where's how's who'll mate yeah yes please tell give let know bit right
    track holding coming left rear
    we're they're still back clear closer race done end enough gain energy ers drs fault few didn't sorry hear get
    seconds push caught want until by safe been anyone anybody rejoin plan planned drop stops stopping
    new another
    zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen
    seventeen eighteen nineteen twenty thirty forty fifty sixty seventy eighty ninety hundred
""".trim().split(Regex("\\s+")).distinct()

// Answers the engineer doesn't have yet, whatever else the sentence says.
private val NOT_YET = setOf(
    "undercut", "teammate", "leader", "leading", "lead", "delta", "fastest", "engine", "gearbox",
    "brake", "brakes", "drs", "traffic", "places", "heavy", "intermediates", "wets",
)
private val PIT = setOf("pit", "pits", "pitting", "pitted", "box", "boxing", "strategy", "rejoin")
// Over game noise "the" is often heard as "he". Before one of these it can only have been "the".
private val AFTER_THE = setOf(
    "tyre", "tyres", "tire", "tires", "gap", "fuel", "battery", "front", "rear", "car", "guy", "lap", "safety",
    "weather", "rain", "damage", "temperature", "temperatures", "pit", "pits", "race", "best", "yellow", "red",
)
private val COPY = setOf("copy", "roger", "understood", "got", "thanks", "ok", "okay")
private val COPY_FILLER = COPY + setOf("that", "it", "mate", "yeah", "yes")
// "you are very quiet" is a remark, not an order to stop the calls.
private val QUIET = setOf("quiet", "silence")
// Words a mute order can carry, so "shut up for the last lap" isn't read as a lap question.
private val MUTE_FILLER = QUIET + setOf(
    "shut", "up", "leave", "me", "alone", "stop", "talking", "talk", "speak", "don't", "no", "not", "can't", "much",
    "i", "to", "too", "please", "be", "keep", "stay", "now", "right", "just", "ok", "okay", "mate", "yeah", "you",
    "can", "for", "a", "bit", "on", "until", "the", "last", "few", "lap", "laps",
)
private val RAIN = setOf("rain", "raining", "rainy", "weather", "wet", "damp", "forecast")

// The team talking about itself or the other car is the same question.
private val SAME = mapOf(
    "we" to "i", "us" to "me", "our" to "my", "we're" to "i'm", "they" to "he", "they're" to "he", "their" to "his",
)

// A second question after "and" starts with one of these; "lift and coast" and "ahead and behind" don't.
private val ASKS = setOf("how", "what", "where", "when", "who", "is", "am", "are", "do", "does", "any", "can", "will",
    "should", "have", "has")

/** Matches on topic words, not whole sentences. When two readings are possible, says so rather than guess. */
class QuestionParser {
    private var lastTopic: Topic? = null
    private var lastTarget: Target? = null

    fun reset() {
        lastTopic = null
        lastTarget = null
    }

    fun parse(text: String): Heard {
        // "don't stop talking" is the opposite of "stop talking"
        val said = text.lowercase().replace("don't stop", "keep").split(' ')
            .filter { it.isNotEmpty() && it != "[unk]" }
            .let { all -> all.filterIndexed { i, w -> w != "he" || all.getOrNull(i + 1) !in AFTER_THE } }
            .map { it.removeSuffix("'s").replace("tire", "tyre") }
            .map { SAME[it] ?: it }
        // Two questions in one breath: answer the first.
        val and = said.indexOf("and")
        if (and > 0 && said.getOrNull(and + 1) in ASKS) {
            val first = understand(said.take(and))
            if (first is Heard.Ask) return first
        }
        return understand(said)
    }

    private fun understand(said: List<String>): Heard {
        val words = said.toSet()
        wholeSentence(words)?.let { return it }
        pitTopic(words)?.let { return it }
        if (notYet(words)) return Heard.NotYet
        val topic = topicOf(words) ?: return command(words)
        val wheel = wheelOf(said)

        if (topic != Topic.GAP && topic != Topic.CATCHING) {
            // "am i behind on fuel" is about us; "what tyres is he on" is about another car.
            val ours = topic == Topic.FUEL || topic == Topic.BATTERY || topic == Topic.FLAGS || topic == Topic.RAIN
            val otherCar = words.any("he", "him", "his", "their", "they", "guy") ||
                (!ours && (words.any("ahead", "behind") || wheel == null && words.all("in", "front")))
            if (otherCar) {
                if (topic != Topic.TYRES && topic != Topic.TYRE_AGE || wheel != null) return Heard.NotYet
                lastTopic = Topic.CAR_TYRES
                return Heard.Ask(Topic.CAR_TYRES, when {
                    "behind" in words -> Target.BEHIND
                    words.any("ahead", "front") -> Target.AHEAD
                    else -> lastTarget ?: Target.AHEAD
                })
            }
            lastTopic = topic
            val oneWheel = wheel.takeIf { topic == Topic.TYRES || topic == Topic.TYRE_TEMPS }
            return Heard.Ask(topic, oneWheel ?: Target.NONE)
        }

        // Wheels and wings are gone by now, so "front" is the car in front.
        val ahead = words.any("ahead", "front")
        // "how far back", but not "come back to me with the gap".
        val behind = "behind" in words ||
            "back" in words && words.any("gap", "far", "close") && !words.any("come", "get")
        if (ahead && behind) return Heard.Unknown
        val named = when {
            ahead -> Target.AHEAD
            behind -> Target.BEHIND
            else -> null
        }
        val iAm = words.any("i'm", "i'll") || "i" in words && words.any("am", "are", "can", "have")
        // "how far behind am i" measures us, so it means the car ahead. "gap ahead" or "the car ahead" name the car,
        // and "what have i got behind" or "how far behind he is" aren't about us at all.
        val aboutUs = topic == Topic.GAP && named != null && words.any("i", "i'm") && "he" !in words &&
            words.any("far", "close", "back", "him", "am", "are", "i'm") &&
            // "are we ok behind" and "have we got anyone close behind" ask what's there; "how far behind" measures us.
            (words.any("how", "far") || !words.any("ok", "okay", "good", "safe", "clear", "have", "got", "anyone", "anybody"))
        // "behind the guy" measures us from him, "the guy behind" names him.
        val fromCar = said.zipWithNext().any { (a, b) ->
            (a == "behind" || a == "ahead") && b in setOf("the", "that", "this", "of")
        }
        val carNamed = !fromCar && (words.any("gap", "gaps", "interval", "car", "guy", "clear") || words.all("the", "one") ||
            "him" !in words && ("from" in words || words.all("to", "the")))
        // "the car i'm behind" could be read either way.
        if (aboutUs && carNamed && "i'm" in words) return Heard.Unknown
        val target = when {
            aboutUs && !carNamed -> if (named == Target.AHEAD) Target.BEHIND else Target.AHEAD
            named != null -> named
            topic == Topic.CATCHING -> chased(words, iAm) ?: lastTarget ?: Target.AHEAD
            else -> lastTarget ?: Target.AHEAD
        }
        lastTopic = topic
        lastTarget = target
        return Heard.Ask(topic, target)
    }

    /** Short phrases whose words would otherwise look like a topic. Every word has to fit, or it isn't one. */
    private fun wholeSentence(w: Set<String>): Heard? {
        fun only(vararg words: String) = w.all { it in words }
        val mute = w.any { it in QUIET } || w.all("shut", "up") || w.all("leave", "alone") ||
            w.any("talk", "talking", "speak") && w.any("stop", "don't", "no", "not", "can't", "much")
        val missed = (w.any("didn't") || w.all("did", "not")) && w.any("catch", "hear", "get")
        return when {
            mute && MUTE_FILLER.containsAll(w) -> Heard.Quiet
            missed && only("i", "didn't", "did", "not", "catch", "hear", "get", "that", "sorry", "it", "you", "what",
                    "say", "again", "mate", "the", "last", "bit") ||
                w.all("what", "was", "that") && only("what", "was", "that", "sorry", "mate") -> Heard.SayAgain
            // "i didn't catch him" is not a request to repeat, nor a question we can read.
            missed -> Heard.Unknown
            w.all("what", "latest") && only("what", "the", "latest", "mate", "then", "so", "is") -> ask(Topic.SUMMARY)
            "i" in w && w.any("lead", "leading") &&
                only("am", "are", "i", "in", "still", "lead", "leading", "the", "race", "now", "mate") ->
                ask(Topic.POSITION)
            // "on" gets dropped
            (w.any("am", "are") && "i" in w || "i'm" in w || w.all("i", "on")) && w.all("last", "lap") &&
                only("am", "are", "i", "i'm", "on", "the", "my", "last", "final", "lap", "now", "yet", "mate") -> ask(Topic.LAPS_LEFT)
            else -> null
        }
    }

    /** Which car "catching" or "pulling away" is about, from who is doing it to whom. */
    private fun chased(w: Set<String>, iAm: Boolean): Target? {
        val car = when {
            "being" in w || "caught" in w && (w.any("get", "getting") || w.any("am", "are") && "him" !in w) -> Target.BEHIND
            // He loses time to us or to anybody: no clue which car he is.
            "he" in w && "i" !in w && w.any("losing", "lose", "lost") -> return null
            iAm -> Target.AHEAD
            w.any("he", "me") -> Target.BEHIND
            w.any("i", "him") -> Target.AHEAD
            else -> return null
        }
        if (!w.any("pulling", "away")) return car
        return if (car == Target.AHEAD) Target.BEHIND else Target.AHEAD
    }

    /** "Rear right", said as two words together; null for none or more than one. */
    private fun wheelOf(said: List<String>): Target? = said.zipWithNext().mapNotNull { (end, side) ->
        when {
            end == "front" && side == "left" -> Target.FRONT_LEFT
            end == "front" && side == "right" -> Target.FRONT_RIGHT
            (end == "rear" || end == "back") && side == "left" -> Target.REAR_LEFT
            (end == "rear" || end == "back") && side == "right" -> Target.REAR_RIGHT
            else -> null
        }
    }.distinct().singleOrNull()

    /** When to stop, or where a stop would put us; null when the sentence isn't about a stop. */
    private fun pitTopic(w: Set<String>): Heard? {
        val rain = w.any { it in RAIN }
        val lap = w.any("lap", "laps")
        val out = "out" in w && "stay" !in w
        val stop = w.any("stop", "stops", "stopping") && !rain && !w.any("gap", "gaps", "talking", "talk") &&
            w.any("when", "next", "need", "should", "plan", "planned", "many", "i'm", "i", "another")
        val latest = "latest" in w && "time" !in w && (lap || w.any("go", "can", "stop"))
        val about = w.any { it in PIT } || stop || latest || w.all("stay", "out") && w.none { it in QUIET } ||
            w.any("come", "coming") && (out || "in" in w) && !rain
        if (!about || w.any("undercut", "teammate", "leader")) return null
        val otherCar = "i" !in w && "i'm" !in w &&
            (w.any("he", "him", "his", "guy", "ahead", "behind") || w.all("in", "front"))
        return when {
            // How a stop went, and what to fit or whether to come in for rain, are still to be built.
            otherCar || "was" in w || rain || w.any("tyre", "tyres") && w.any("what", "which") -> Heard.NotYet
            out || w.any("rejoin", "position", "place", "places", "lose", "losing", "drop", "where") ->
                ask(Topic.PIT_REJOIN)
            else -> ask(Topic.PIT_WINDOW)
        }
    }

    private fun ask(topic: Topic): Heard {
        lastTopic = topic
        return Heard.Ask(topic, Target.NONE)
    }

    private fun notYet(w: Set<String>): Boolean {
        val tyres = w.any("tyre", "tyres", "these", "them")
        val gap = w.any("gap", "gaps", "far", "close")
        val rain = w.any { it in RAIN }
        return w.any { it in NOT_YET && !(it == "fastest" && "my" in w && "who" !in w) } ||
            "stopped" in w && !rain ||
            "come" in w && w.any("out", "in") && (!rain || "should" in w) ||
            // Fuel to the finish and laps to the finish we do know.
            "finish" in w && !tyres && !w.any("fuel", "lap", "laps", "far", "long", "close") ||
            "who" in w && !gap ||
            // Which tyre to fit is an estimate.
            tyres && (w.any("best", "next") || "should" in w && "save" !in w) ||
            w.all("make", "end") && "fuel" !in w && !tyres ||
            "track" in w && w.any("temperature", "temperatures", "temps", "temp") ||
            "sector" in w && w.any("part", "half") ||
            w.any("gap", "gaps") && w.any("stop", "every", "more", "p", "position", "number") ||
            w.all("what", "time", "need")
    }

    /** First match wins, so the specific topics come before the general ones. */
    private fun topicOf(w: Set<String>): Topic? {
        val tyres = w.any("tyre", "tyres", "rubber")
        val lap = w.any("lap", "laps")
        val rain = w.any { it in RAIN }
        val pace = w.any("losing", "lose", "lost", "gaining", "gain")
        // How long they'll last: nobody knows, but their age and wear are what the driver needs to judge it.
        val these = tyres || w.any("these", "them")
        val tyreLife = these && "done" !in w && (
            "left" in w && w.any("lap", "laps", "life") || w.any("longer", "survive", "make", "finish") ||
                "laps" in w && w.any("can", "will") || "last" in w && w.any("will", "can", "long"))
        return when {
            tyreLife && !w.any("fuel", "lift") -> Topic.TYRES
            w.any("penalty", "penalties", "warning", "warnings", "limits") -> Topic.PENALTIES
            w.any("temperature", "temperatures", "temps", "temp") ||
                tyres && w.any("hot", "cold", "overheating") -> Topic.TYRE_TEMPS
            (tyres || "these" in w) && w.any("old", "age") ||
                (tyres || "these" in w) && ("laps" in w && w.any("on", "done") || w.all("long", "been")) -> Topic.TYRE_AGE
            // Before tyres: "is my front left damaged" is about the damage.
            w.any("damage", "damaged", "broken") -> Topic.DAMAGE
            w.any("battery", "charge", "deployment", "energy", "ers") -> Topic.BATTERY
            tyres || w.any("grip", "wear", "worn") ||
                w.any("front", "rear") && w.any("left", "right") && "in" !in w -> Topic.TYRES
            w.any("fuel", "save", "saving", "lift") -> Topic.FUEL
            // "the red car" is a car, not a flag
            w.any("safety", "virtual", "flag", "flags") ||
                w.any("yellow", "red", "blue") && !w.any("car", "guy") -> Topic.FLAGS
            rain -> Topic.RAIN
            w.any("wing", "floor", "diffuser") -> Topic.DAMAGE
            // "gaining time" is about lap time; with a car named it's the same as catching it.
            pace && w.any("where", "sector", "sectors") -> Topic.SECTOR_LOSS
            pace && w.any("ahead", "behind", "front", "him", "he") -> Topic.CATCHING
            w.any("sector", "sectors") && !w.any("best", "fastest") || pace && "time" in w ||
                "much" in w && w.any("losing", "lose", "lost") -> Topic.SECTOR_LOSS
            w.any("far", "close", "long") && w.any("end", "finish") -> Topic.LAPS_LEFT
            lap && (w.any("left", "remaining", "many", "final") || w.all("to", "go")) ||
                w.all("how", "long") && w.any("left", "go") ||
                w.all("how", "far", "go") ||
                // "is this the last lap", as opposed to "what is my last lap".
                lap && w.all("is", "last") && w.any("this", "it") && ("my" !in w || "this" in w && !w.any("what", "time")) ||
                "lap" in w && "what" in w && w.any("on", "i", "it", "this") &&
                    !w.any("time", "last", "that", "did", "was") -> Topic.LAPS_LEFT
            w.any("best", "fastest") && !w.any("sector", "sectors") -> Topic.BEST_LAP
            lap && w.any("last", "previous", "time", "times", "was", "did") || "pace" in w -> Topic.LAST_LAP
            w.any("catch", "catching", "caught", "closing", "closer", "gaining", "pulling") -> Topic.CATCHING
            w.any("gap", "interval", "far", "close") -> Topic.GAP
            // A bare "and behind" carries on from the last car question.
            w.any("ahead", "behind") || w.all("in", "front") ||
                "front" in w && (lastTopic == Topic.GAP || lastTopic == Topic.CATCHING) ->
                if (lastTopic == Topic.CATCHING) Topic.CATCHING else Topic.GAP
            w.any("position", "place", "p") || w.all("where", "i") && w.any("am", "are") -> Topic.POSITION
            w.any("status", "update", "report") ||
                "how" in w && w.any("doing", "looking", "going") -> Topic.SUMMARY
            else -> null
        }
    }

    /** Only reached when no topic matched, so "copy that, how are my tyres" is about tyres. */
    private fun command(w: Set<String>): Heard {
        val talking = w.any("talk", "talking", "speak")
        return when {
            // "he" has no topic here: it's a question about another car that we can't answer.
            w.any("he", "him", "his") -> Heard.NotYet
            "why" in w -> Heard.Unknown
            w.all("shut", "up") || w.all("leave", "alone") ||
                talking && w.any("stop", "don't", "no", "not", "can't", "much") -> Heard.Quiet
            talking -> Heard.Talk
            "repeat" in w || "again" in w && w.any("say", "come", "that", "what") ||
                w.all("what", "say") -> Heard.SayAgain
            w.any { it in COPY } && COPY_FILLER.containsAll(w) -> Heard.Copy
            else -> Heard.Unknown
        }
    }

    private fun Set<String>.any(vararg words: String) = words.any { it in this }
    private fun Set<String>.all(vararg words: String) = words.all { it in this }
}
