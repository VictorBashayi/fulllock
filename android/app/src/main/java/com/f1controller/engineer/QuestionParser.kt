package com.f1controller.engineer

/** Question numbers, shared with the PC. */
enum class Topic(val code: Int) {
    GAP(1), CATCHING(2), POSITION(3), LAPS_LEFT(4), TYRES(5), TYRE_TEMPS(6), TYRE_AGE(7), LAST_LAP(8),
    BEST_LAP(9), SECTOR_LOSS(10), FUEL(11), BATTERY(12), FLAGS(13), RAIN(14), DAMAGE(15), SUMMARY(16)
}

enum class Target(val code: Int) { NONE(0), AHEAD(1), BEHIND(2) }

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
    zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen
    seventeen eighteen nineteen twenty thirty forty fifty sixty seventy eighty ninety hundred
""".trim().split(Regex("\\s+")).distinct()

// Answers the engineer doesn't have yet, whatever else the sentence says.
private val NOT_YET = setOf(
    "pit", "pits", "pitting", "pitted", "box", "boxing", "undercut", "teammate", "leader", "leading",
    "lead", "penalty", "penalties", "warning", "warnings", "limits", "delta", "fastest", "engine", "gearbox",
    "brake", "brakes", "stopped", "traffic", "places", "latest", "heavy", "pace", "strategy", "intermediates",
    "wets", "finish",
)
private val COPY = setOf("copy", "roger", "understood", "got", "thanks")
private val COPY_FILLER = COPY + setOf("that", "it", "ok", "okay", "mate", "yeah", "yes")
// "you are very quiet" is a remark, not an order to stop the calls.
private val QUIET = setOf("quiet", "silence")
private val QUIET_FILLER = QUIET +
    setOf("please", "be", "keep", "now", "just", "ok", "okay", "mate", "yeah", "you", "can", "for", "a", "bit")

/** Matches on topic words, not whole sentences. When two readings are possible, says so rather than guess. */
class QuestionParser {
    private var lastTopic: Topic? = null
    private var lastTarget: Target? = null

    fun reset() {
        lastTopic = null
        lastTarget = null
    }

    fun parse(text: String): Heard {
        val words = text.lowercase().split(' ')
            .filter { it.isNotEmpty() && it != "[unk]" }
            .map { it.removeSuffix("'s").replace("tire", "tyre") }
            .toSet()
        if (notYet(words)) return Heard.NotYet
        val topic = topicOf(words) ?: return command(words)

        if (topic != Topic.GAP && topic != Topic.CATCHING) {
            // "am i behind on fuel" is about us; "what tyres is he on" is about another car.
            val ours = topic == Topic.FUEL || topic == Topic.BATTERY || topic == Topic.FLAGS || topic == Topic.RAIN
            val otherCar = words.any("he", "him", "his", "their", "they", "guy") ||
                (!ours && (words.any("ahead", "behind") || words.all("in", "front")))
            if (otherCar) return Heard.NotYet
            lastTopic = topic
            return Heard.Ask(topic, Target.NONE)
        }

        // "front" alone is usually a wheel or a wing.
        val ahead = "ahead" in words || words.all("in", "front")
        val behind = "behind" in words
        if (ahead && behind) return Heard.Unknown
        val named = when {
            ahead -> Target.AHEAD
            behind -> Target.BEHIND
            else -> null
        }
        val iAm = words.any("i'm", "i'll") || words.all("am", "i") || words.all("can", "i")
        // "how far behind am i" measures us, so it means the car ahead. "gap ahead" or "the car ahead" name the car.
        val aboutUs = topic == Topic.GAP && named != null && ("i'm" in words || words.all("am", "i"))
        val carNamed = words.any("gap", "gaps", "interval", "car", "guy")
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

    /** Which car "catching" or "pulling away" is about, from who is doing it to whom. */
    private fun chased(w: Set<String>, iAm: Boolean): Target? {
        val car = when {
            w.any("caught", "being") -> Target.BEHIND
            iAm -> Target.AHEAD
            w.any("he", "me") -> Target.BEHIND
            w.any("i", "him") -> Target.AHEAD
            else -> return null
        }
        if (!w.any("pulling", "away")) return car
        return if (car == Target.AHEAD) Target.BEHIND else Target.AHEAD
    }

    private fun notYet(w: Set<String>): Boolean {
        val tyres = w.any("tyre", "tyres", "these", "them")
        val gap = w.any("gap", "gaps", "far", "close")
        return w.any { it in NOT_YET } ||
            w.all("stay", "out") && "quiet" !in w ||
            "come" in w && w.any("out", "in") ||
            "who" in w && !gap ||
            "when" in w && w.any("catch", "catching") ||
            // Tyre life and tyre choice are estimates. "front left" is a wheel, not laps left.
            tyres && "left" in w && w.any("lap", "laps", "much", "life") ||
            tyres && w.any("longer", "survive", "make", "next") ||
            tyres && "last" in w && w.any("will", "can", "long") ||
            tyres && (w.any("best") || "should" in w && "save" !in w) ||
            w.all("make", "end") && "fuel" !in w ||
            "track" in w && w.any("temperature", "temperatures", "temps", "temp") ||
            "sector" in w && w.any("part", "half") ||
            w.any("gap", "gaps") && w.any("stop", "every", "more", "p", "position", "number") ||
            w.all("what", "time", "need")
    }

    /** First match wins, so the specific topics come before the general ones. */
    private fun topicOf(w: Set<String>): Topic? {
        val tyres = w.any("tyre", "tyres", "rubber")
        val lap = w.any("lap", "laps")
        return when {
            w.any("temperature", "temperatures", "temps", "temp") ||
                tyres && w.any("hot", "cold", "overheating") -> Topic.TYRE_TEMPS
            (tyres || "these" in w) && w.any("old", "age") ||
                (tyres || "these" in w) && w.all("laps", "on") -> Topic.TYRE_AGE
            w.any("battery", "charge", "deployment") -> Topic.BATTERY
            tyres || w.any("grip", "wear", "worn") ||
                w.any("front", "rear") && w.any("left", "right") && "in" !in w -> Topic.TYRES
            w.any("fuel", "save", "saving", "lift") -> Topic.FUEL
            "safety" in w || w.any("flag", "flags") -> Topic.FLAGS
            w.any("rain", "raining", "rainy", "weather", "wet", "damp", "forecast") -> Topic.RAIN
            w.any("damage", "damaged", "broken", "wing", "floor", "diffuser") -> Topic.DAMAGE
            w.any("sector", "sectors") && "best" !in w ||
                w.any("losing", "lose", "lost") && w.any("where", "time", "sector", "sectors") -> Topic.SECTOR_LOSS
            lap && (w.any("left", "remaining", "many", "final") || w.all("to", "go")) ||
                w.all("how", "long") && w.any("left", "go") ||
                w.all("how", "far", "go") ||
                // "is this the last lap", as opposed to "what is my last lap".
                lap && w.all("is", "last") && w.any("this", "it") && "my" !in w ||
                "lap" in w && "what" in w && w.any("on", "we", "it") &&
                    !w.any("time", "last", "that", "did", "was") -> Topic.LAPS_LEFT
            "best" in w && !w.any("sector", "sectors") -> Topic.BEST_LAP
            lap && w.any("last", "previous", "time", "times", "was", "did") -> Topic.LAST_LAP
            w.any("catch", "catching", "caught", "closing", "gaining", "pulling") -> Topic.CATCHING
            w.any("gap", "interval", "far", "close") -> Topic.GAP
            // A bare "and behind" carries on from the last car question.
            w.any("ahead", "behind") || w.all("in", "front") ->
                if (lastTopic == Topic.CATCHING) Topic.CATCHING else Topic.GAP
            w.any("position", "place", "p") || w.all("where", "am", "i") -> Topic.POSITION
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
            w.any { it in QUIET } && QUIET_FILLER.containsAll(w) || w.all("shut", "up") || w.all("leave", "alone") ||
                talking && w.any("stop", "don't", "no", "not", "much") -> Heard.Quiet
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
